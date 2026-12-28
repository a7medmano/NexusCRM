namespace NexusCRM.Domain;

public enum ActivityType
{
    Call = 1,
    Email = 2,
    Meeting = 3,
    Task = 4,
    Note = 5,
}

/// <summary>
/// Something a salesperson has to do, or did. Overdue is computed, never stored: a stored flag
/// goes stale the moment the clock moves.
/// </summary>
public sealed class Activity : AuditableEntity, ITenantScoped
{
    public const int SubjectMaxLength = 160;
    public const int NotesMaxLength = 2000;

    private Activity()
    {
    }

    public Guid TenantId { get; set; }

    public Guid? DealId { get; private set; }

    public Guid? ContactId { get; private set; }

    public ActivityType Type { get; private set; }

    public string Subject { get; private set; } = string.Empty;

    public string? Notes { get; private set; }

    public DateTimeOffset DueAt { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public Guid OwnerUserId { get; private set; }

    public bool IsDone => CompletedAt is not null;

    public static Activity Create(
        Guid tenantId,
        Guid ownerUserId,
        ActivityType type,
        string subject,
        DateTimeOffset dueAt,
        Guid? dealId = null,
        Guid? contactId = null,
        string? notes = null)
    {
        if (tenantId == Guid.Empty)
        {
            throw new DomainValidationException(DomainErrorCodes.ValidationFailed, "An activity must belong to a tenant.");
        }

        if (ownerUserId == Guid.Empty)
        {
            throw new DomainValidationException(DomainErrorCodes.ValidationFailed, "An activity must have an owner.");
        }

        if (dealId is null && contactId is null)
        {
            throw new DomainValidationException(
                DomainErrorCodes.ValidationFailed,
                "An activity must be attached to a deal or a contact.");
        }

        var trimmedSubject = (subject ?? string.Empty).Trim();
        if (trimmedSubject.Length is 0 or > SubjectMaxLength)
        {
            throw new DomainValidationException(
                DomainErrorCodes.ValidationFailed,
                $"The subject must be between 1 and {SubjectMaxLength} characters.");
        }

        return new Activity
        {
            TenantId = tenantId,
            OwnerUserId = ownerUserId,
            Type = type,
            Subject = trimmedSubject,
            DueAt = dueAt,
            DealId = dealId,
            ContactId = contactId,
            Notes = TrimNotes(notes),
        };
    }

    public bool IsOverdue(DateTimeOffset now) => !IsDone && DueAt < now;

    /// <summary>Completing twice is not an error: a client that retries must not get a 409.</summary>
    public void Complete(DateTimeOffset now) => CompletedAt ??= now;

    public void Reschedule(DateTimeOffset dueAt, string? subject = null, string? notes = null)
    {
        DueAt = dueAt;
        if (!string.IsNullOrWhiteSpace(subject))
        {
            var trimmed = subject.Trim();
            if (trimmed.Length > SubjectMaxLength)
            {
                throw new DomainValidationException(
                    DomainErrorCodes.ValidationFailed,
                    $"The subject must be at most {SubjectMaxLength} characters.");
            }

            Subject = trimmed;
        }

        Notes = TrimNotes(notes) ?? Notes;
    }

    private static string? TrimNotes(string? notes)
    {
        var trimmed = notes?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        if (trimmed.Length > NotesMaxLength)
        {
            throw new DomainValidationException(
                DomainErrorCodes.ValidationFailed,
                $"The notes must be at most {NotesMaxLength} characters.");
        }

        return trimmed;
    }
}
