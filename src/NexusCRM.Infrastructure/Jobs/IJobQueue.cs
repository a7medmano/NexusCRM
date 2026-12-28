namespace NexusCRM.Infrastructure.Jobs;

/// <summary>
/// The dispatch side of background work. Redis implements this in production; an in-process
/// channel implements it for local runs and tests. The interface is deliberately tiny, because
/// the queue is not the source of truth: the jobs table is.
/// </summary>
public interface IJobQueue
{
    ValueTask EnqueueAsync(JobMessage message, CancellationToken cancellationToken = default);

    /// <summary>Returns null when nothing arrived within the timeout.</summary>
    ValueTask<JobMessage?> DequeueAsync(TimeSpan timeout, CancellationToken cancellationToken = default);
}
