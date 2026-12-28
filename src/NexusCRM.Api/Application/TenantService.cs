using NexusCRM.Api.Contracts;
using NexusCRM.Domain;
using NexusCRM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace NexusCRM.Api.Application;

/// <summary>The workspace itself: its name, its plan and how many people are in it.</summary>
public sealed class TenantService(AppDbContext dbContext)
{
    public async Task<TenantResponse> GetAsync(CancellationToken cancellationToken)
    {
        var tenant = await dbContext.Tenants
            .SingleOrDefaultAsync(row => row.Id == dbContext.CurrentTenantId, cancellationToken)
            ?? throw new DomainNotFoundException(DomainErrorCodes.NotFound, "No such workspace.");

        var members = await dbContext.Users.CountAsync(cancellationToken);
        return Map(tenant, members);
    }

    public async Task<TenantResponse> UpdateAsync(UpdateTenantRequest request, Guid actorId, CancellationToken cancellationToken)
    {
        var tenant = await dbContext.Tenants
            .SingleOrDefaultAsync(row => row.Id == dbContext.CurrentTenantId, cancellationToken)
            ?? throw new DomainNotFoundException(DomainErrorCodes.NotFound, "No such workspace.");

        var changes = new List<string>();

        if (!string.IsNullOrWhiteSpace(request.Name))
        {
            tenant.Rename(request.Name);
            changes.Add("name");
        }

        if (request.Plan is not null)
        {
            tenant.ChangePlan(request.Plan.Value);
            changes.Add("plan");
        }

        if (changes.Count == 0)
        {
            throw new DomainValidationException(
                DomainErrorCodes.ValidationFailed,
                "Send a name, a plan, or both.");
        }

        dbContext.AuditEvents.Add(AuditEvent.Record(
            tenant.Id,
            actorId,
            "tenant.updated",
            "tenant",
            tenant.Id,
            "{\"fields\":[\"" + string.Join("\",\"", changes) + "\"]}"));

        await dbContext.SaveChangesAsync(cancellationToken);

        var members = await dbContext.Users.CountAsync(cancellationToken);
        return Map(tenant, members);
    }

    private static TenantResponse Map(Tenant tenant, int members) => new(
        tenant.Id,
        tenant.Name,
        tenant.Slug,
        tenant.Plan,
        members,
        tenant.CreatedAt);
}
