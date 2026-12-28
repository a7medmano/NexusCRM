namespace NexusCRM.Infrastructure.Jobs;

/// <summary>Bound from the Jobs configuration section.</summary>
public sealed class JobOptions
{
    public const string SectionName = "Jobs";

    /// <summary>Stops the worker entirely. Tests that drive the processor by hand set this false.</summary>
    public bool Enabled { get; set; } = true;

    public int MaxAttempts { get; set; } = 5;

    /// <summary>How often the worker asks the queue for work when it is empty.</summary>
    public int PollSeconds { get; set; } = 2;

    /// <summary>How often the maintenance loop enqueues one overdue-activity sweep per tenant.</summary>
    public int SweepIntervalMinutes { get; set; } = 15;
}
