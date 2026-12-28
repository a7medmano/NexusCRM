using System.Security.Claims;
using NexusCRM.Api.Application;
using NexusCRM.Api.Common;
using NexusCRM.Api.Contracts;
using NexusCRM.Domain;

namespace NexusCRM.Api.Endpoints;

public static class UserEndpoints
{
    public static IEndpointRouteBuilder MapUserEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/users")
            .WithTags("Users")
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitingExtensions.ReadPolicy);

        group.MapGet("/", async (
            UserService users,
            int page = 1,
            int pageSize = 20,
            CancellationToken cancellationToken = default) =>
            Results.Ok(await users.ListAsync(page, pageSize, cancellationToken)))
        .WithSummary("List the people in this workspace")
        .RequireAuthorization(RolePermissions.Policy(Permission.UsersRead))
        .Produces<PageResponse<UserResponse>>();

        group.MapPost("/", async (
            CreateUserRequest request,
            ClaimsPrincipal principal,
            UserService users,
            HttpContext http,
            CancellationToken cancellationToken) =>
        {
            var invalid = Validation.Validate(request, http);
            if (invalid is not null)
            {
                return invalid;
            }

            var role = principal.Role() ?? UserRole.Viewer;
            var created = await users.CreateAsync(request, role, cancellationToken);
            return Results.Created($"/api/v1/users/{created.Id}", created);
        })
        .WithSummary("Add a person to the workspace")
        .WithDescription("Only an owner can add another owner. The email has to be unused across the whole platform.")
        .RequireAuthorization(RolePermissions.Policy(Permission.UsersManage))
        .Produces<UserResponse>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPatch("/{id:guid}", async (
            Guid id,
            UpdateUserRequest request,
            ClaimsPrincipal principal,
            UserService users,
            HttpContext http,
            CancellationToken cancellationToken) =>
        {
            var invalid = Validation.Validate(request, http);
            if (invalid is not null)
            {
                return invalid;
            }

            var role = principal.Role() ?? UserRole.Viewer;
            return Results.Ok(await users.UpdateAsync(id, request, role, principal.RequireUserId(), cancellationToken));
        })
        .WithSummary("Change a person's role or deactivate them")
        .WithDescription("The last active owner cannot be demoted or deactivated: the workspace would be left without one.")
        .RequireAuthorization(RolePermissions.Policy(Permission.UsersManage))
        .Produces<UserResponse>()
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status409Conflict);

        return app;
    }
}
