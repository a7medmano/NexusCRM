using NexusCRM.Domain;

namespace NexusCRM.Infrastructure.Tenancy;

/// <summary>
/// Scoped holder for the current tenant. One instance per request (or per job), filled by the
/// authentication middleware or by the job worker before any query runs.
///
/// It is deliberately not settable from an HTTP header or a query string: the only writers are
/// code that has already proved who is asking (the token) or which tenant a job belongs to
/// (the job row).
/// </summary>
public sealed class TenantContext : ITenantContext
{
    public Guid? TenantId { get; private set; }

    public Guid RequireTenantId() =>
        TenantId ?? throw new InvalidOperationException(
            "No tenant is set for this unit of work. Requests set it from the access token; jobs set it from the job row.");

    public void SetTenant(Guid tenantId)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("A tenant id cannot be empty.", nameof(tenantId));
        }

        TenantId = tenantId;
    }

    public void Clear() => TenantId = null;
}

/// <summary>Used by design-time tooling (dotnet ef) where there is no request and no tenant.</summary>
public sealed class NullTenantContext : ITenantContext
{
    public Guid? TenantId => null;

    public Guid RequireTenantId() =>
        throw new InvalidOperationException("There is no tenant at design time.");
}
