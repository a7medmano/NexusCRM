namespace NexusCRM.Domain;

/// <summary>
/// The tenant the current unit of work belongs to. Requests fill it from the access token;
/// background jobs fill it from the job row. The persistence layer reads it for its global
/// filters, so "which tenant is this?" has exactly one answer per operation.
/// </summary>
public interface ITenantContext
{
    /// <summary>Null when nothing has set it. The query filters treat null as "no rows".</summary>
    Guid? TenantId { get; }

    Guid RequireTenantId();
}
