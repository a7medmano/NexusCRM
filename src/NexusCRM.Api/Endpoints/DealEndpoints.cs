using System.Security.Claims;
using NexusCRM.Api.Application;
using NexusCRM.Api.Common;
using NexusCRM.Api.Contracts;
using NexusCRM.Domain;

namespace NexusCRM.Api.Endpoints;

public static class DealEndpoints
{
    public static IEndpointRouteBuilder MapDealEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/deals")
            .WithTags("Deals")
            .RequireAuthorization();

        group.MapGet("/", async (
            DealService deals,
            DealStage? stage = null,
            Guid? ownerUserId = null,
            Guid? contactId = null,
            int page = 1,
            int pageSize = 20,
            CancellationToken cancellationToken = default) =>
            Results.Ok(await deals.ListAsync(stage, ownerUserId, contactId, page, pageSize, cancellationToken)))
        .WithSummary("List deals")
        .RequireAuthorization(RolePermissions.Policy(Permission.DealsRead))
        .RequireRateLimiting(RateLimitingExtensions.ReadPolicy)
        .Produces<PageResponse<DealResponse>>();

        group.MapGet("/{id:guid}", async (Guid id, DealService deals, CancellationToken cancellationToken) =>
            Results.Ok(await deals.GetAsync(id, cancellationToken)))
        .WithSummary("One deal")
        .RequireAuthorization(RolePermissions.Policy(Permission.DealsRead))
        .RequireRateLimiting(RateLimitingExtensions.ReadPolicy)
        .Produces<DealResponse>()
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/", async (
            CreateDealRequest request,
            ClaimsPrincipal principal,
            DealService deals,
            HttpContext http,
            CancellationToken cancellationToken) =>
        {
            var invalid = Validation.Validate(request, http);
            if (invalid is not null)
            {
                return invalid;
            }

            var created = await deals.CreateAsync(request, principal.RequireUserId(), cancellationToken);
            return Results.Created($"/api/v1/deals/{created.Id}", created);
        })
        .WithSummary("Create a deal")
        .WithDescription("amountMinor is an integer in the currency's minor unit: 125000 is 1,250.00. Requires an Idempotency-Key header.")
        .RequireAuthorization(RolePermissions.Policy(Permission.DealsWrite))
        .RequireRateLimiting(RateLimitingExtensions.WritePolicy)
        .AddEndpointFilter<IdempotencyFilter>()
        .Produces<DealResponse>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPatch("/{id:guid}", async (
            Guid id,
            UpdateDealRequest request,
            ClaimsPrincipal principal,
            DealService deals,
            HttpContext http,
            CancellationToken cancellationToken) =>
        {
            var invalid = Validation.Validate(request, http);
            if (invalid is not null)
            {
                return invalid;
            }

            return Results.Ok(await deals.UpdateAsync(id, request, principal.RequireUserId(), cancellationToken));
        })
        .WithSummary("Update a deal's details")
        .WithDescription("A closed deal cannot be edited: reopen it first, so a won deal cannot silently change last quarter's numbers.")
        .RequireAuthorization(RolePermissions.Policy(Permission.DealsWrite))
        .RequireRateLimiting(RateLimitingExtensions.WritePolicy)
        .Produces<DealResponse>()
        .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/{id:guid}/stage", async (
            Guid id,
            ChangeDealStageRequest request,
            ClaimsPrincipal principal,
            DealService deals,
            HttpContext http,
            CancellationToken cancellationToken) =>
        {
            var invalid = Validation.Validate(request, http);
            if (invalid is not null)
            {
                return invalid;
            }

            return Results.Ok(await deals.ChangeStageAsync(id, request, principal.RequireUserId(), cancellationToken));
        })
        .WithSummary("Move a deal to another stage")
        .WithDescription("Won and Lost are terminal. The move is audited, invalidates the report cache and queues a notification job.")
        .RequireAuthorization(RolePermissions.Policy(Permission.DealsWrite))
        .RequireRateLimiting(RateLimitingExtensions.WritePolicy)
        .AddEndpointFilter<IdempotencyFilter>()
        .Produces<DealResponse>()
        .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapDelete("/{id:guid}", async (
            Guid id,
            ClaimsPrincipal principal,
            DealService deals,
            CancellationToken cancellationToken) =>
        {
            await deals.DeleteAsync(id, principal.RequireUserId(), cancellationToken);
            return Results.NoContent();
        })
        .WithSummary("Delete a deal")
        .RequireAuthorization(RolePermissions.Policy(Permission.DealsWrite))
        .RequireRateLimiting(RateLimitingExtensions.WritePolicy)
        .Produces(StatusCodes.Status204NoContent);

        return app;
    }
}
