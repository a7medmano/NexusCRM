using System.Threading.Channels;

namespace NexusCRM.Infrastructure.Jobs;

/// <summary>
/// The fallback queue: a bounded channel in this process. Used by tests and by a deployment that
/// has no Redis. It loses messages on restart - which is why the worker also requeues every
/// queued row from the database when it starts.
/// </summary>
public sealed class InMemoryJobQueue : IJobQueue
{
    private readonly Channel<JobMessage> _channel = Channel.CreateBounded<JobMessage>(
        new BoundedChannelOptions(1000)
        {
            FullMode = BoundedChannelFullMode.DropWrite,
            SingleReader = true,
        });

    public ValueTask EnqueueAsync(JobMessage message, CancellationToken cancellationToken = default) =>
        _channel.Writer.WriteAsync(message, cancellationToken);

    public async ValueTask<JobMessage?> DequeueAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);

        try
        {
            return await _channel.Reader.ReadAsync(timeoutSource.Token);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }
}
