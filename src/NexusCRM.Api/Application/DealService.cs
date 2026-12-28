using System.Text.Json;
using NexusCRM.Api.Common;
using NexusCRM.Api.Contracts;
using NexusCRM.Domain;
using NexusCRM.Infrastructure.Caching;
using NexusCRM.Infrastructure.Jobs;
using NexusCRM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace NexusCRM.Api.Application;

/// <summary>
/// The pipeline. A deal always belongs to a contact of the same tenant, and every write that
/// changes the pipeline invalidates the cached report, so the numbers a client reads are never
/// older than the last write.
/// </summary>
public sealed class DealService(
    AppDbContext dbContext,
    JobDispatcher jobs,
    DashboardCache dashboardCache,
    TimeProvider timeProvider)
{
    public async Task<PageResponse<DealResponse>> ListAsync(
        DealStage? stage,
        Guid? ownerUserId,
        Guid? contactId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var (normalisedPage, normalisedSize) = Paging.Normalise(page, pageSize);

        var query = dbContext.Deals.AsNoTracking();

        if (stage is not null)
        {
            query = query.Where(deal => deal.Stage == stage);
        }

        if (ownerUserId is not null)
        {
            query = query.Where(deal => deal.OwnerUserId == ownerUserId);
        }

        if (contactId is not null)
        {
            query = query.Where(deal => deal.ContactId == contactId);
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(deal => deal.CreatedAt)
            .Skip((normalisedPage - 1) * normalisedSize)
            .Take(normalisedSize)
            .ToListAsync(cancellationToken);

        return Paging.ToResponse(items.Select(Map).ToList(), normalisedPage, normalisedSize, total);
    }

    public async Task<DealResponse> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Map(await FindAsync(id, cancellationToken));

    public async Task<DealResponse> CreateAsync(
        CreateDealRequest request,
        Guid callerId,
        CancellationToken cancellationToken)
    {
        var contact = await dbContext.Contacts
            .SingleOrDefaultAsync(row => row.Id == request.ContactId, cancellationToken)
            ?? throw new DomainNotFoundException(
                DomainErrorCodes.NotFound,
                "No such contact in this workspace, so a deal cannot be attached to it.");

        var ownerId = request.OwnerUserId ?? callerId;
        await EnsureActiveOwnerAsync(ownerId, cancellationToken);

        var deal = Deal.Create(
            dbContext.CurrentTenantId,
            contact.Id,
            ownerId,
            request.Title,
            request.AmountMinor,
            request.Currency,
            request.ExpectedCloseDate);

        dbContext.Deals.Add(deal);
        dbContext.AuditEvents.Add(AuditEvent.Record(
            dbContext.CurrentTenantId,
            callerId,
            "deal.created",
            "deal",
            deal.Id,
            JsonSerializer.Serialize(new { amountMinor = deal.AmountMinor, currency = deal.Currency })));

        await dbContext.SaveChangesAsync(cancellationToken);
        await dashboardCache.InvalidateAsync(dbContext.CurrentTenantId, cancellationToken);

        return Map(deal);
    }

    public async Task<DealResponse> UpdateAsync(
        Guid id,
        UpdateDealRequest request,
        Guid callerId,
        CancellationToken cancellationToken)
    {
        var deal = await FindAsync(id, cancellationToken);

        deal.UpdateDetails(request.Title, request.AmountMinor, request.Currency, request.ExpectedCloseDate);

        dbContext.AuditEvents.Add(AuditEvent.Record(
            dbContext.CurrentTenantId,
            callerId,
            "deal.updated",
            "deal",
            deal.Id));

        await dbContext.SaveChangesAsync(cancellationToken);
        await dashboardCache.InvalidateAsync(dbContext.CurrentTenantId, cancellationToken);

        return Map(deal);
    }

    /// <summary>
    /// Moving a deal is the write that matters: it changes the forecast, so it is audited, it
    /// invalidates the report cache, and it queues a notification job.
    /// </summary>
    public async Task<DealResponse> ChangeStageAsync(
        Guid id,
        ChangeDealStageRequest request,
        Guid callerId,
        CancellationToken cancellationToken)
    {
        var deal = await FindAsync(id, cancellationToken);
        var previous = deal.Stage;

        deal.MoveToStage(request.Stage, timeProvider.GetUtcNow());

        dbContext.AuditEvents.Add(AuditEvent.Record(
            dbContext.CurrentTenantId,
            callerId,
            "deal.stage_changed",
            "deal",
            deal.Id,
            JsonSerializer.Serialize(new { from = previous.ToString(), to = deal.Stage.ToString() })));

        await dbContext.SaveChangesAsync(cancellationToken);
        await dashboardCache.InvalidateAsync(dbContext.CurrentTenantId, cancellationToken);

        if (previous != deal.Stage)
        {
            await jobs.EnqueueAsync(
                dbContext.CurrentTenantId,
                JobType.DealStageChanged,
                JsonSerializer.Serialize(new { dealId = deal.Id, stage = deal.Stage.ToString() }),
                cancellationToken: cancellationToken);
        }

        return Map(deal);
    }

    public async Task DeleteAsync(Guid id, Guid callerId, CancellationToken cancellationToken)
    {
        var deal = await FindAsync(id, cancellationToken);

        dbContext.Deals.Remove(deal);
        dbContext.AuditEvents.Add(AuditEvent.Record(
            dbContext.CurrentTenantId,
            callerId,
            "deal.deleted",
            "deal",
            deal.Id));

        await dbContext.SaveChangesAsync(cancellationToken);
        await dashboardCache.InvalidateAsync(dbContext.CurrentTenantId, cancellationToken);
    }

    private async Task<Deal> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await dbContext.Deals.SingleOrDefaultAsync(deal => deal.Id == id, cancellationToken)
        ?? throw new DomainNotFoundException(
            DomainErrorCodes.NotFound,
            "No such deal in this workspace.");

    private async Task EnsureActiveOwnerAsync(Guid userId, CancellationToken cancellationToken)
    {
        var exists = await dbContext.Users.AnyAsync(user => user.Id == userId && user.IsActive, cancellationToken);
        if (!exists)
        {
            throw new DomainValidationException(
                DomainErrorCodes.ValidationFailed,
                "The owner must be an active user of this workspace.");
        }
    }

    private static DealResponse Map(Deal deal) => new(
        deal.Id,
        deal.Title,
        deal.ContactId,
        deal.OwnerUserId,
        deal.AmountMinor,
        Money.Format(deal.AmountMinor, deal.Currency),
        deal.Currency,
        deal.Stage,
        deal.IsOpen,
        deal.ExpectedCloseDate,
        deal.ClosedAt,
        deal.CreatedAt,
        deal.UpdatedAt);
}
