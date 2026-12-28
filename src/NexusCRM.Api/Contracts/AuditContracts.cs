namespace NexusCRM.Api.Contracts;

public sealed record AuditEventResponse(
    Guid Id,
    string Action,
    string EntityType,
    Guid? EntityId,
    Guid? ActorUserId,
    string? Metadata,
    DateTimeOffset CreatedAt);
