using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;

namespace NexusCRM.Infrastructure.Caching;

/// <summary>
/// The read cache for the pipeline report. The key always starts with the tenant id, so a cache
/// entry cannot be served to the wrong workspace even if the payload shape changes later.
///
/// Redis backs it in production; an in-memory cache backs it when no Redis is configured. Writes
/// that change a pipeline invalidate the key, so the cache is a performance decision and not a
/// correctness one - the worst case is a slower read, never a wrong number.
/// </summary>
public sealed class DashboardCache(IDistributedCache cache, ILogger<DashboardCache> logger)
{
    public static readonly TimeSpan DefaultTtl = TimeSpan.FromSeconds(60);

    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    public static string Key(Guid tenantId) => $"nexuscrm:dashboard:{tenantId:N}";

    public async Task<T?> GetAsync<T>(Guid tenantId, CancellationToken cancellationToken = default)
        where T : class
    {
        try
        {
            var payload = await cache.GetStringAsync(Key(tenantId), cancellationToken);
            return payload is null ? null : JsonSerializer.Deserialize<T>(payload, SerializerOptions);
        }
        catch (Exception exception)
        {
            // A cache that is down must never take the API down with it.
            logger.LogWarning(exception, "Reading the dashboard cache failed; falling through to the database.");
            return null;
        }
    }

    public async Task SetAsync<T>(Guid tenantId, T value, CancellationToken cancellationToken = default)
        where T : class
    {
        try
        {
            await cache.SetStringAsync(
                Key(tenantId),
                JsonSerializer.Serialize(value, SerializerOptions),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = DefaultTtl },
                cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Writing the dashboard cache failed; the response is still correct.");
        }
    }

    public async Task InvalidateAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        try
        {
            await cache.RemoveAsync(Key(tenantId), cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Invalidating the dashboard cache failed; the entry expires on its own.");
        }
    }
}
