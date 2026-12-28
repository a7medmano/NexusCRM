using System.Security.Claims;
using NexusCRM.Api.Application;
using NexusCRM.Api.Common;
using NexusCRM.Api.Contracts;
using NexusCRM.Domain;

namespace NexusCRM.Api.Endpoints;

public static class TenantEndpoints
{
    public static IEndpointRouteBuilder MapTenantEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/tenant")
            .WithTags("Workspace")
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitingExtensions.ReadPolicy);

        group.MapGet("/", async (TenantService tenants, CancellationToken cancellationToken) =>
            Results.Ok(await tenants.GetAsync(cancellationToken)))
        .WithSummary("The current workspace")
        .RequireAuthorization(RolePermissions.Policy(Permission.UsersRead))
        .Produces<TenantResponse>();

        group.MapPatch("/", async (
            UpdateTenantRequest request,
            ClaimsPrincipal principal,
            TenantService tenants,
            HttpContext http,
            CancellationToken cancellationToken) =>
        {
            var invalid = Validation.Validate(request, http);
            if (invalid is not null)
            {
                return invalid;
            }

            return Results.Ok(await tenants.UpdateAsync(request, principal.RequireUserId(), cancellationToken));
        })
        .WithSummary("Rename the workspace or change its plan")
        .WithDescription("Owner only: the workspace itself belongs to the role that owns it.")
        .RequireAuthorization(RolePermissions.Policy(Permission.TenantManage))
        .Produces<TenantResponse>()
        .ProducesProblem(StatusCodes.Status403Forbidden);

        return app;
    }
}
