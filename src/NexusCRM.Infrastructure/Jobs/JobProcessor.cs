using System.Text.Json;
using NexusCRM.Domain;
using NexusCRM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace NexusCRM.Infrastructure.Jobs;

/// <summary>
/// Runs one job. It is a scoped service on purpose: the worker creates a scope per job, sets the
/// tenant from the message, and only then touches the database - so a job can never read or
/// write another tenant's rows, for the same reason a request cannot.
/// </summary>
public sealed class JobProcessor(
    AppDbContext dbContext,
    IJobQueue queue,
    TimeProvider timeProvider,
    IOptions<JobOptions> options,
    ILogger<JobProcessor> logger)
{
    public async Task<bool> ProcessAsync(Guid jobId, CancellationToken cancellationToken = default)
    {
        var job = await dbContext.Jobs.SingleOrDefaultAsync(row => row.Id == jobId, cancellationToken);
        if (job is null)
        {
            logger.LogWarning("Job {JobId} is not visible in tenant {TenantId}; dropping the message.", jobId, dbContext.CurrentTenantId);
            return false;
        }

        if (job.Status == JobStatus.Succeeded)
        {
            return false;
        }

        var now = timeProvider.GetUtcNow();
        if (job.RunAfter > now)
        {
            return false;
        }

        job.MarkRunning();
        await dbContext.SaveChangesAsync(cancellationToken);

        try
        {
            await ExecuteAsync(job, cancellationToken);
            job.MarkSucceeded(timeProvider.GetUtcNow());
            await dbContext.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Job {JobId} ({Type}) succeeded.", job.Id, job.Type);
            return true;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Job {JobId} ({Type}) failed.", job.Id, job.Type);

            var willRetry = job.MarkFailed(exception.Message, timeProvider.GetUtcNow(), options.Value.MaxAttempts);
            await dbContext.SaveChangesAsync(cancellationToken);

            if (willRetry)
            {
                await queue.EnqueueAsync(new JobMessage(job.TenantId, job.Id), cancellationToken);
            }

            return false;
        }
    }

    private async Task ExecuteAsync(JobRecord job, CancellationToken cancellationToken)
    {
        switch (job.Type)
        {
            case JobType.WelcomeEmail:
                await HandleWelcomeAsync(job, cancellationToken);
                break;

            case JobType.DealStageChanged:
                await HandleDealStageChangedAsync(job, cancellationToken);
                break;

            case JobType.OverdueActivitySweep:
                await HandleOverdueSweepAsync(job, cancellationToken);
                break;

            default:
                throw new InvalidOperationException($"No handler is registered for job type {job.Type}.");
        }
    }

    /// <summary>
    /// Sending mail is out of scope for a demo deployment, so the job records the notification it
    /// would have sent. The audit row is the evidence that the job ran and what it decided.
    /// </summary>
    private async Task HandleWelcomeAsync(JobRecord job, CancellationToken cancellationToken)
    {
        var payload = ParsePayload(job);
        var email = payload.TryGetProperty("email", out var value) ? value.GetString() : null;

        dbContext.AuditEvents.Add(AuditEvent.Record(
            job.TenantId,
            null,
            "user.welcome_sent",
            "user",
            payload.TryGetProperty("userId", out var id) && Guid.TryParse(id.GetString(), out var userId) ? userId : null,
            JsonSerializer.Serialize(new { email })));

        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Welcome notification recorded for {Email}.", email);
    }

    private async Task HandleDealStageChangedAsync(JobRecord job, CancellationToken cancellationToken)
    {
        var payload = ParsePayload(job);
        var dealId = payload.TryGetProperty("dealId", out var id) && Guid.TryParse(id.GetString(), out var parsed) ? parsed : (Guid?)null;
        var stage = payload.TryGetProperty("stage", out var stageValue) ? stageValue.GetString() : null;

        dbContext.AuditEvents.Add(AuditEvent.Record(
            job.TenantId,
            null,
            "deal.stage_changed",
            "deal",
            dealId,
            JsonSerializer.Serialize(new { stage })));

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// The recurring job: finds activities that are past due and still open, and records the
    /// reminder batch. One row per sweep, not one per activity, so the audit log stays readable.
    /// </summary>
    private async Task HandleOverdueSweepAsync(JobRecord job, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var overdue = await dbContext.Activities
            .Where(activity => activity.CompletedAt == null && activity.DueAt < now)
            .Select(activity => activity.Id)
            .ToListAsync(cancellationToken);

        dbContext.AuditEvents.Add(AuditEvent.Record(
            job.TenantId,
            null,
            "activities.overdue_swept",
            "activity",
            null,
            JsonSerializer.Serialize(new { count = overdue.Count })));

        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Overdue sweep found {Count} activities.", overdue.Count);
    }

    private static JsonElement ParsePayload(JobRecord job)
    {
        using var document = JsonDocument.Parse(job.Payload);
        return document.RootElement.Clone();
    }
}
