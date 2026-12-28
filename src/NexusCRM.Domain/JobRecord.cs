namespace NexusCRM.Domain;

public enum JobStatus
{
    Queued = 1,
    Running = 2,
    Succeeded = 3,
    Failed = 4,
}

public enum JobType
{
    WelcomeEmail = 1,
    DealStageChanged = 2,
    OverdueActivitySweep = 3,
}

/// <summary>
/// A unit of background work, stored in PostgreSQL and dispatched through Redis. The row is the
/// source of truth - the queue only carries the id - so a flushed Redis or a crashed worker
/// cannot lose work, and the queue can always be rebuilt from <see cref="JobStatus.Queued"/> rows.
/// </summary>
public sealed class JobRecord : AuditableEntity, ITenantScoped
{
    private JobRecord()
    {
    }

    public Guid TenantId { get; set; }

    public JobType Type { get; private set; }

    /// <summary>JSON payload. Deliberately opaque here: the handler owns its shape.</summary>
    public string Payload { get; private set; } = "{}";

    public JobStatus Status { get; private set; } = JobStatus.Queued;

    public int Attempts { get; private set; }

    /// <summary>Earliest time the worker may pick this up (backoff after a failure).</summary>
    public DateTimeOffset RunAfter { get; private set; }

    public string? LastError { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    /// <summary>
    /// Makes enqueueing idempotent: two identical requests in flight produce one job, because
    /// the unique index on (TenantId, DeduplicationKey) refuses the second row.
    /// </summary>
    public string? DeduplicationKey { get; private set; }

    public static JobRecord Create(
        Guid tenantId,
        JobType type,
        string payload,
        DateTimeOffset runAfter,
        string? deduplicationKey = null)
    {
        if (tenantId == Guid.Empty)
        {
            throw new DomainValidationException(DomainErrorCodes.ValidationFailed, "A job must belong to a tenant.");
        }

        return new JobRecord
        {
            TenantId = tenantId,
            Type = type,
            Payload = string.IsNullOrWhiteSpace(payload) ? "{}" : payload,
            Status = JobStatus.Queued,
            RunAfter = runAfter,
            DeduplicationKey = string.IsNullOrWhiteSpace(deduplicationKey) ? null : deduplicationKey,
        };
    }

    public void MarkRunning() => Status = JobStatus.Running;

    public void MarkSucceeded(DateTimeOffset now)
    {
        Status = JobStatus.Succeeded;
        CompletedAt = now;
        LastError = null;
    }

    /// <summary>
    /// Records the failure and either schedules a retry with exponential backoff or gives up.
    /// Returns true when the job will run again.
    /// </summary>
    public bool MarkFailed(string error, DateTimeOffset now, int maxAttempts)
    {
        Attempts++;
        LastError = Truncate(error, 1000);

        if (Attempts >= maxAttempts)
        {
            Status = JobStatus.Failed;
            CompletedAt = now;
            return false;
        }

        Status = JobStatus.Queued;
        var delaySeconds = Math.Pow(2, Attempts) * 5;
        RunAfter = now.AddSeconds(delaySeconds);
        return true;
    }

    public bool IsRunnable(DateTimeOffset now) => Status == JobStatus.Queued && RunAfter <= now;

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];
}
