using NexusCRM.Domain;

namespace NexusCRM.Api.Contracts;

public sealed record JobResponse(
    Guid Id,
    JobType Type,
    JobStatus Status,
    int Attempts,
    DateTimeOffset RunAfter,
    DateTimeOffset? CompletedAt,
    string? LastError,
    DateTimeOffset CreatedAt);

public sealed record JobSummaryResponse(
    int Queued,
    int Running,
    int Succeeded,
    int Failed,
    IReadOnlyList<JobResponse> Recent);
