using NexusCRM.Domain;
using NexusCRM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace NexusCRM.Infrastructure.Jobs;

/// <summary>
/// Writes the job row, then hands the id to the queue. The order matters: if the process dies
/// between the two, the row is still queued and the worker's recovery picks it up. Enqueueing
/// first would let a message point at a row that does not exist.
/// </summary>
public sealed class JobDispatcher(
    AppDbContext dbContext,
    IJobQueue queue,
    TimeProvider timeProvider,
    ILogger<JobDispatcher> logger)
{
    public async Task<JobRecord?> EnqueueAsync(
        Guid tenantId,
        JobType type,
        string payload,
        string? deduplicationKey = null,
        CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(deduplicationKey))
        {
            var existing = await dbContext.Jobs
                .FirstOrDefaultAsync(job => job.DeduplicationKey == deduplicationKey, cancellationToken);
            if (existing is not null)
            {
                return existing;
            }
        }

        var job = JobRecord.Create(tenantId, type, payload, timeProvider.GetUtcNow(), deduplicationKey);
        dbContext.Jobs.Add(job);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException) when (!string.IsNullOrWhiteSpace(deduplicationKey))
        {
            // Two requests raced on the same deduplication key. The unique index picked a
            // winner; this caller returns the winner's row instead of failing the request.
            dbContext.Entry(job).State = EntityState.Detached;
            var winner = await dbContext.Jobs
                .FirstOrDefaultAsync(row => row.DeduplicationKey == deduplicationKey, cancellationToken);

            if (winner is not null)
            {
                return winner;
            }

            throw;
        }

        await queue.EnqueueAsync(new JobMessage(tenantId, job.Id), cancellationToken);
        logger.LogInformation("Enqueued {Type} job {JobId} for tenant {TenantId}.", type, job.Id, tenantId);
        return job;
    }
}
