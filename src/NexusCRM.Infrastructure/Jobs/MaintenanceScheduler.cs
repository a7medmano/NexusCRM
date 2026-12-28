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
/// The clock behind the recurring work: once per interval it enqueues one overdue-activity sweep
/// per tenant. Enqueueing per tenant (rather than one global job) is what keeps the sweep inside
/// the tenant boundary - the job carries its tenant, and the worker sets it before querying.
/// </summary>
public sealed class MaintenanceScheduler(
    IServiceScopeFactory scopeFactory,
    IOptions<JobOptions> options,
    ILogger<MaintenanceScheduler> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        var interval = TimeSpan.FromMinutes(Math.Max(1, options.Value.SweepIntervalMinutes));

        // First sweep shortly after startup so a fresh deployment shows the job working, then
        // on the configured cadence.
        await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);

        using var timer = new PeriodicTimer(interval);
        do
        {
            try
            {
                await SweepAsync(stoppingToken);
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "The maintenance scheduler failed a sweep and will retry next tick.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task SweepAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tenantContext = scope.ServiceProvider.GetRequiredService<TenantContext>();
        var dispatcher = scope.ServiceProvider.GetRequiredService<JobDispatcher>();
        var timeProvider = scope.ServiceProvider.GetRequiredService<TimeProvider>();

        var tenants = await dbContext.Tenants
            .Select(tenant => tenant.Id)
            .ToListAsync(cancellationToken);

        var now = timeProvider.GetUtcNow();
        var bucket = now.ToString("yyyyMMddHH", System.Globalization.CultureInfo.InvariantCulture);

        foreach (var tenantId in tenants)
        {
            tenantContext.SetTenant(tenantId);
            await dispatcher.EnqueueAsync(
                tenantId,
                JobType.OverdueActivitySweep,
                "{}",
                deduplicationKey: $"sweep:{tenantId:N}:{bucket}",
                cancellationToken);
        }

        logger.LogInformation("Enqueued overdue sweeps for {Count} tenants.", tenants.Count);
    }
}
