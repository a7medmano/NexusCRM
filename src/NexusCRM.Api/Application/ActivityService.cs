using NexusCRM.Api.Common;
using NexusCRM.Api.Contracts;
using NexusCRM.Domain;
using NexusCRM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace NexusCRM.Api.Application;

/// <summary>Follow-ups on deals and contacts, with "overdue" computed against the clock at read time.</summary>
public sealed class ActivityService(AppDbContext dbContext, TimeProvider timeProvider)
{
    public async Task<PageResponse<ActivityResponse>> ListAsync(
        bool overdueOnly,
        Guid? dealId,
        Guid? contactId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var (normalisedPage, normalisedSize) = Paging.Normalise(page, pageSize);
        var now = timeProvider.GetUtcNow();

        var query = dbContext.Activities.AsNoTracking();

        if (overdueOnly)
        {
            query = query.Where(activity => activity.CompletedAt == null && activity.DueAt < now);
        }

        if (dealId is not null)
        {
            query = query.Where(activity => activity.DealId == dealId);
        }

        if (contactId is not null)
        {
            query = query.Where(activity => activity.ContactId == contactId);
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(activity => activity.DueAt)
            .Skip((normalisedPage - 1) * normalisedSize)
            .Take(normalisedSize)
            .ToListAsync(cancellationToken);

        return Paging.ToResponse(
            items.Select(activity => Map(activity, now)).ToList(),
            normalisedPage,
            normalisedSize,
            total);
    }

    public async Task<ActivityResponse> CreateAsync(
        CreateActivityRequest request,
        Guid callerId,
        CancellationToken cancellationToken)
    {
        if (request.DealId is not null)
        {
            var dealExists = await dbContext.Deals.AnyAsync(deal => deal.Id == request.DealId, cancellationToken);
            if (!dealExists)
            {
                throw new DomainNotFoundException(DomainErrorCodes.NotFound, "No such deal in this workspace.");
            }
        }

        if (request.ContactId is not null)
        {
            var contactExists = await dbContext.Contacts.AnyAsync(contact => contact.Id == request.ContactId, cancellationToken);
            if (!contactExists)
            {
                throw new DomainNotFoundException(DomainErrorCodes.NotFound, "No such contact in this workspace.");
            }
        }

        var activity = Activity.Create(
            dbContext.CurrentTenantId,
            callerId,
            request.Type,
            request.Subject,
            request.DueAt,
            request.DealId,
            request.ContactId,
            request.Notes);

        dbContext.Activities.Add(activity);
        dbContext.AuditEvents.Add(AuditEvent.Record(
            dbContext.CurrentTenantId,
            callerId,
            "activity.created",
            "activity",
            activity.Id));

        await dbContext.SaveChangesAsync(cancellationToken);
        return Map(activity, timeProvider.GetUtcNow());
    }

    /// <summary>Completing an activity twice is not an error - the domain keeps the first timestamp.</summary>
    public async Task<ActivityResponse> CompleteAsync(Guid id, Guid callerId, CancellationToken cancellationToken)
    {
        var activity = await dbContext.Activities
            .SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new DomainNotFoundException(DomainErrorCodes.NotFound, "No such activity in this workspace.");

        activity.Complete(timeProvider.GetUtcNow());

        dbContext.AuditEvents.Add(AuditEvent.Record(
            dbContext.CurrentTenantId,
            callerId,
            "activity.completed",
            "activity",
            activity.Id));

        await dbContext.SaveChangesAsync(cancellationToken);
        return Map(activity, timeProvider.GetUtcNow());
    }

    private static ActivityResponse Map(Activity activity, DateTimeOffset now) => new(
        activity.Id,
        activity.Type,
        activity.Subject,
        activity.Notes,
        activity.DueAt,
        activity.CompletedAt,
        activity.IsOverdue(now),
        activity.DealId,
        activity.ContactId,
        activity.OwnerUserId,
        activity.CreatedAt);
}
