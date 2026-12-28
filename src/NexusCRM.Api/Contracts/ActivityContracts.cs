using System.ComponentModel.DataAnnotations;
using NexusCRM.Domain;

namespace NexusCRM.Api.Contracts;

public sealed record CreateActivityRequest
{
    [Required]
    public ActivityType Type { get; init; } = ActivityType.Task;

    [Required, StringLength(Activity.SubjectMaxLength, MinimumLength = 2)]
    public string Subject { get; init; } = string.Empty;

    [Required]
    public DateTimeOffset DueAt { get; init; }

    public Guid? DealId { get; init; }

    public Guid? ContactId { get; init; }

    [StringLength(Activity.NotesMaxLength)]
    public string? Notes { get; init; }
}

public sealed record ActivityResponse(
    Guid Id,
    ActivityType Type,
    string Subject,
    string? Notes,
    DateTimeOffset DueAt,
    DateTimeOffset? CompletedAt,
    bool IsOverdue,
    Guid? DealId,
    Guid? ContactId,
    Guid OwnerUserId,
    DateTimeOffset CreatedAt);
