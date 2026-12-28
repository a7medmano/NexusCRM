namespace NexusCRM.Domain;

/// <summary>
/// Base for every stored row: an id the application assigns (UUID v7, so ids sort by creation
/// time) and the two timestamps the persistence layer owns. Entities never set these
/// themselves - a caller that can set CreatedAt can also rewrite history.
/// </summary>
public abstract class AuditableEntity
{
    public Guid Id { get; internal set; } = Guid.CreateVersion7();

    public DateTimeOffset CreatedAt { get; internal set; }

    public DateTimeOffset UpdatedAt { get; internal set; }
}
