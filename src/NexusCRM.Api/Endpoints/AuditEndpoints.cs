using NexusCRM.Api.Application;
using NexusCRM.Api.Common;
using NexusCRM.Api.Contracts;
using NexusCRM.Domain;

namespace NexusCRM.Api.Endpoints;

public static class AuditEndpoints
{
    public static IEndpointRouteBuilder MapAuditEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/audit", async (
            AuditService audit,
            int page = 1,
            int pageSize = 20,
            CancellationToken cancellationToken = default) =>
            Results.Ok(await audit.ListAsync(page, pageSize, cancellationToken)))
        .WithTags("Audit")
        .WithSummary("This workspace's audit trail, newest first")
        .RequireAuthorization(RolePermissions.Policy(Permission.AuditRead))
        .RequireRateLimiting(RateLimitingExtensions.ReadPolicy)
        .Produces<PageResponse<AuditEventResponse>>();

        return app;
    }
}
