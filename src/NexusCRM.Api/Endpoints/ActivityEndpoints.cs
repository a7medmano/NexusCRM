using System.Security.Claims;
using NexusCRM.Api.Application;
using NexusCRM.Api.Common;
using NexusCRM.Api.Contracts;
using NexusCRM.Domain;

namespace NexusCRM.Api.Endpoints;

public static class ActivityEndpoints
{
    public static IEndpointRouteBuilder MapActivityEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/activities")
            .WithTags("Activities")
            .RequireAuthorization();

        group.MapGet("/", async (
            ActivityService activities,
            bool overdueOnly = false,
            Guid? dealId = null,
            Guid? contactId = null,
            int page = 1,
            int pageSize = 20,
            CancellationToken cancellationToken = default) =>
            Results.Ok(await activities.ListAsync(overdueOnly, dealId, contactId, page, pageSize, cancellationToken)))
        .WithSummary("List activities")
        .WithDescription("overdueOnly=true returns the open activities whose due date has passed.")
        .RequireAuthorization(RolePermissions.Policy(Permission.ActivitiesRead))
        .RequireRateLimiting(RateLimitingExtensions.ReadPolicy)
        .Produces<PageResponse<ActivityResponse>>();

        group.MapPost("/", async (
            CreateActivityRequest request,
            ClaimsPrincipal principal,
            ActivityService activities,
            HttpContext http,
            CancellationToken cancellationToken) =>
        {
            var invalid = Validation.Validate(request, http);
            if (invalid is not null)
            {
                return invalid;
            }

            var created = await activities.CreateAsync(request, principal.RequireUserId(), cancellationToken);
            return Results.Created($"/api/v1/activities/{created.Id}", created);
        })
        .WithSummary("Create an activity")
        .RequireAuthorization(RolePermissions.Policy(Permission.ActivitiesWrite))
        .RequireRateLimiting(RateLimitingExtensions.WritePolicy)
        .Produces<ActivityResponse>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/{id:guid}/complete", async (
            Guid id,
            ClaimsPrincipal principal,
            ActivityService activities,
            CancellationToken cancellationToken) =>
            Results.Ok(await activities.CompleteAsync(id, principal.RequireUserId(), cancellationToken)))
        .WithSummary("Mark an activity done")
        .WithDescription("Completing twice is not an error: the first completion time is kept.")
        .RequireAuthorization(RolePermissions.Policy(Permission.ActivitiesWrite))
        .RequireRateLimiting(RateLimitingExtensions.WritePolicy)
        .Produces<ActivityResponse>()
        .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }
}
