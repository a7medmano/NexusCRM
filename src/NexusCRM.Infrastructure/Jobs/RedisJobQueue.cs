using StackExchange.Redis;
using Microsoft.Extensions.Logging;

namespace NexusCRM.Infrastructure.Jobs;

/// <summary>
/// The production queue: a Redis list used as a FIFO (<c>LPUSH</c> to the head, <c>RPOP</c> from
/// the tail). Only the job id travels; the row in PostgreSQL stays the source of truth.
///
/// Redis is a queue, not a database, so the design does not depend on it being perfect: if the
/// connection drops, this class logs once and falls back to the in-process channel so work keeps
/// moving on the same host, and the worker's startup recovery puts anything a lost queue dropped
/// back in line.
/// </summary>
public sealed class RedisJobQueue : IJobQueue
{
    public const string QueueKey = "nexuscrm:jobs";

    private readonly IConnectionMultiplexer _redis;
    private readonly InMemoryJobQueue _fallback = new();
    private readonly ILogger<RedisJobQueue> _logger;
    private bool _degraded;

    public RedisJobQueue(IConnectionMultiplexer redis, ILogger<RedisJobQueue> logger)
    {
        _redis = redis;
        _logger = logger;
    }

    public async ValueTask EnqueueAsync(JobMessage message, CancellationToken cancellationToken = default)
    {
        if (_degraded)
        {
            await _fallback.EnqueueAsync(message, cancellationToken);
            return;
        }

        try
        {
            var database = _redis.GetDatabase();
            await database.ListLeftPushAsync(QueueKey, message.ToString());
        }
        catch (RedisException exception)
        {
            Degrade(exception);
            await _fallback.EnqueueAsync(message, cancellationToken);
        }
    }

    public async ValueTask<JobMessage?> DequeueAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        if (_degraded)
        {
            return await _fallback.DequeueAsync(timeout, cancellationToken);
        }

        var deadline = DateTimeOffset.UtcNow.Add(timeout);
        try
        {
            var database = _redis.GetDatabase();
            while (DateTimeOffset.UtcNow < deadline && !cancellationToken.IsCancellationRequested)
            {
                var value = await database.ListRightPopAsync(QueueKey);
                if (value.HasValue && JobMessage.TryParse(value, out var message))
                {
                    return message;
                }

                await Task.Delay(200, cancellationToken);
            }

            return null;
        }
        catch (RedisException exception)
        {
            Degrade(exception);
            return await _fallback.DequeueAsync(timeout, cancellationToken);
        }
    }

    private void Degrade(RedisException exception)
    {
        if (_degraded)
        {
            return;
        }

        _degraded = true;
        _logger.LogError(
            exception,
            "Redis is unreachable; the job queue is running in-process for this host until it reconnects.");
    }
}
