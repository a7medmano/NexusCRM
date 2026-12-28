using NexusCRM.Api.Contracts;
using NexusCRM.Domain;
using NexusCRM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace NexusCRM.Api.Application;

/// <summary>
/// Read-only view of the background queue for the workspace. It is the evidence a reviewer can
/// look at after a write: the job row, its attempts and its outcome.
/// </summary>
public sealed class JobService(AppDbContext dbContext)
{
    public async Task<JobSummaryResponse> SummaryAsync(CancellationToken cancellationToken)
    {
        var counts = await dbContext.Jobs
            .GroupBy(job => job.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);

        int CountOf(JobStatus status) => counts.FirstOrDefault(entry => entry.Status == status)?.Count ?? 0;

        var recent = await dbContext.Jobs
            .AsNoTracking()
            .OrderByDescending(job => job.CreatedAt)
            .Take(20)
            .ToListAsync(cancellationToken);

        return new JobSummaryResponse(
            CountOf(JobStatus.Queued),
            CountOf(JobStatus.Running),
            CountOf(JobStatus.Succeeded),
            CountOf(JobStatus.Failed),
            recent.Select(job => new JobResponse(
                job.Id,
                job.Type,
                job.Status,
                job.Attempts,
                job.RunAfter,
                job.CompletedAt,
                job.LastError,
                job.CreatedAt)).ToList());
    }
}
