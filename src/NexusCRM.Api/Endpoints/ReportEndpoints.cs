using NexusCRM.Api.Application;
using NexusCRM.Api.Common;
using NexusCRM.Api.Contracts;
using NexusCRM.Domain;

namespace NexusCRM.Api.Endpoints;

public static class ReportEndpoints
{
    public static IEndpointRouteBuilder MapReportEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/reports/pipeline", async (
            ReportService reports,
            bool refresh = false,
            CancellationToken cancellationToken = default) =>
            Results.Ok(await reports.GetAsync(refresh, cancellationToken)))
        .WithTags("Reports")
        .WithSummary("Pipeline totals by stage and currency")
        .WithDescription("Cached per workspace in Redis for 60 seconds; refresh=true recomputes and replaces the entry.")
        .RequireAuthorization(RolePermissions.Policy(Permission.ReportsRead))
        .RequireRateLimiting(RateLimitingExtensions.ReadPolicy)
        .Produces<PipelineReportResponse>();

        return app;
    }
}
