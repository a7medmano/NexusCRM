using NexusCRM.Api.Common;
using NexusCRM.Api.Contracts;
using NexusCRM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace NexusCRM.Api.Application;

/// <summary>The workspace's own history, newest first. Tenant-scoped, so an admin sees only their own.</summary>
public sealed class AuditService(AppDbContext dbContext)
{
    public async Task<PageResponse<AuditEventResponse>> ListAsync(
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var (normalisedPage, normalisedSize) = Paging.Normalise(page, pageSize);

        var query = dbContext.AuditEvents.AsNoTracking();
        var total = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(audit => audit.CreatedAt)
            .Skip((normalisedPage - 1) * normalisedSize)
            .Take(normalisedSize)
            .ToListAsync(cancellationToken);

        return Paging.ToResponse(
            items.Select(audit => new AuditEventResponse(
                audit.Id,
                audit.Action,
                audit.EntityType,
                audit.EntityId,
                audit.ActorUserId,
                audit.Metadata,
                audit.CreatedAt)).ToList(),
            normalisedPage,
            normalisedSize,
            total);
    }
}
