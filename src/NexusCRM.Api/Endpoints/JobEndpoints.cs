using NexusCRM.Api.Application;
using NexusCRM.Api.Common;
using NexusCRM.Api.Contracts;
using NexusCRM.Domain;

namespace NexusCRM.Api.Endpoints;

public static class JobEndpoints
{
    public static IEndpointRouteBuilder MapJobEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/jobs", async (JobService jobs, CancellationToken cancellationToken) =>
            Results.Ok(await jobs.SummaryAsync(cancellationToken)))
        .WithTags("Jobs")
        .WithSummary("Background jobs for this workspace")
        .WithDescription("Counts per status plus the twenty most recent rows. This is the evidence that a queued job ran.")
        .RequireAuthorization(RolePermissions.Policy(Permission.JobsRead))
        .RequireRateLimiting(RateLimitingExtensions.ReadPolicy)
        .Produces<JobSummaryResponse>();

        return app;
    }
}
