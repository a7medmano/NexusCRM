namespace NexusCRM.Domain;

/// <summary>
/// An append-only record of what happened in a tenant: who did it, to what, and when. The audit
/// trail is tenant-scoped like the data it describes, so one tenant's admins can never read
/// another's history.
/// </summary>
public sealed class AuditEvent : AuditableEntity, ITenantScoped
{
    public const int ActionMaxLength = 80;
    public const int EntityTypeMaxLength = 60;
    public const int MetadataMaxLength = 2000;

    private AuditEvent()
    {
    }

    public Guid TenantId { get; set; }

    public Guid? ActorUserId { get; private set; }

    public string Action { get; private set; } = string.Empty;

    public string EntityType { get; private set; } = string.Empty;

    public Guid? EntityId { get; private set; }

    public string? Metadata { get; private set; }

    public static AuditEvent Record(
        Guid tenantId,
        Guid? actorUserId,
        string action,
        string entityType,
        Guid? entityId = null,
        string? metadata = null)
    {
        if (tenantId == Guid.Empty)
        {
            throw new DomainValidationException(DomainErrorCodes.ValidationFailed, "An audit event must belong to a tenant.");
        }

        return new AuditEvent
        {
            TenantId = tenantId,
            ActorUserId = actorUserId,
            Action = Clamp(action, ActionMaxLength, "action"),
            EntityType = Clamp(entityType, EntityTypeMaxLength, "entity type"),
            EntityId = entityId,
            Metadata = string.IsNullOrWhiteSpace(metadata) ? null : Clamp(metadata, MetadataMaxLength, "metadata"),
        };
    }

    private static string Clamp(string? value, int maxLength, string field)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            throw new DomainValidationException(DomainErrorCodes.ValidationFailed, $"The {field} is required.");
        }

        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}
