using NexusCRM.Domain;
using NexusCRM.Infrastructure.Persistence;
using NexusCRM.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace NexusCRM.Infrastructure.Jobs;

/// <summary>
/// The consumer. Two things worth knowing:
///
/// 1. Recovery on startup. The queue is allowed to lose messages (Redis restart, in-process
///    fallback, crashed host), so the worker re-enqueues every queued row in the database before
///    it starts reading. That query is the one place that runs without a tenant, and it is
///    explicitly marked as such.
///
/// 2. One scope per job, with the tenant set from the message before anything else runs. The job
///    then behaves exactly like a request that happens to have no user.
/// </summary>
public sealed class JobWorker(
    IServiceScopeFactory scopeFactory,
    IJobQueue queue,
    IOptions<JobOptions> options,
    ILogger<JobWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            logger.LogInformation("The job worker is disabled by configuration.");
            return;
        }

        await RecoverAsync(stoppingToken);

        var pollTimeout = TimeSpan.FromSeconds(Math.Max(1, options.Value.PollSeconds));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var message = await queue.DequeueAsync(pollTimeout, stoppingToken);
                if (message is null)
                {
                    continue;
                }

                await ProcessAsync(message.Value, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                // The loop must survive anything a single job can do to it.
                logger.LogError(exception, "The job worker caught an unhandled error and is still running.");
                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
            }
        }
    }

    private async Task ProcessAsync(JobMessage message, CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();

        var tenantContext = scope.ServiceProvider.GetRequiredService<TenantContext>();
        tenantContext.SetTenant(message.TenantId);

        var processor = scope.ServiceProvider.GetRequiredService<JobProcessor>();
        await processor.ProcessAsync(message.JobId, cancellationToken);
    }

    /// <summary>
    /// Deliberate cross-tenant read: this is the queue's own bookkeeping, not tenant data being
    /// served. It is the only query in the application that calls IgnoreQueryFilters on jobs.
    /// </summary>
    private async Task RecoverAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();

        var pending = await dbContext.Jobs
            .IgnoreQueryFilters()
            .Where(job => job.Status == JobStatus.Queued && job.RunAfter <= now)
            .OrderBy(job => job.CreatedAt)
            .Take(500)
            .Select(job => new { job.TenantId, job.Id })
            .ToListAsync(cancellationToken);

        foreach (var job in pending)
        {
            await queue.EnqueueAsync(new JobMessage(job.TenantId, job.Id), cancellationToken);
        }

        if (pending.Count > 0)
        {
            logger.LogInformation("Re-queued {Count} pending jobs from the database.", pending.Count);
        }
    }
}
