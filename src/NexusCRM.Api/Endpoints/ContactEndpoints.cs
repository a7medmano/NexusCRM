using System.Security.Claims;
using NexusCRM.Api.Application;
using NexusCRM.Api.Common;
using NexusCRM.Api.Contracts;
using NexusCRM.Domain;

namespace NexusCRM.Api.Endpoints;

public static class ContactEndpoints
{
    public static IEndpointRouteBuilder MapContactEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/contacts")
            .WithTags("Contacts")
            .RequireAuthorization();

        group.MapGet("/", async (
            ContactService contacts,
            string? search = null,
            ContactStatus? status = null,
            Guid? ownerUserId = null,
            int page = 1,
            int pageSize = 20,
            CancellationToken cancellationToken = default) =>
            Results.Ok(await contacts.ListAsync(search, status, ownerUserId, page, pageSize, cancellationToken)))
        .WithSummary("List contacts")
        .WithDescription("Search matches name, email or company. The list only ever contains this workspace's contacts.")
        .RequireAuthorization(RolePermissions.Policy(Permission.ContactsRead))
        .RequireRateLimiting(RateLimitingExtensions.ReadPolicy)
        .Produces<PageResponse<ContactResponse>>();

        group.MapGet("/{id:guid}", async (Guid id, ContactService contacts, CancellationToken cancellationToken) =>
            Results.Ok(await contacts.GetAsync(id, cancellationToken)))
        .WithSummary("One contact")
        .WithDescription("A contact of another workspace answers 404, exactly like an id that does not exist.")
        .RequireAuthorization(RolePermissions.Policy(Permission.ContactsRead))
        .RequireRateLimiting(RateLimitingExtensions.ReadPolicy)
        .Produces<ContactResponse>()
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/", async (
            CreateContactRequest request,
            ClaimsPrincipal principal,
            ContactService contacts,
            HttpContext http,
            CancellationToken cancellationToken) =>
        {
            var invalid = Validation.Validate(request, http);
            if (invalid is not null)
            {
                return invalid;
            }

            var created = await contacts.CreateAsync(request, principal.RequireUserId(), cancellationToken);
            return Results.Created($"/api/v1/contacts/{created.Id}", created);
        })
        .WithSummary("Create a contact")
        .WithDescription("Requires an Idempotency-Key header: a retried request returns the first answer instead of a second contact.")
        .RequireAuthorization(RolePermissions.Policy(Permission.ContactsWrite))
        .RequireRateLimiting(RateLimitingExtensions.WritePolicy)
        .AddEndpointFilter<IdempotencyFilter>()
        .Produces<ContactResponse>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPatch("/{id:guid}", async (
            Guid id,
            UpdateContactRequest request,
            ClaimsPrincipal principal,
            ContactService contacts,
            HttpContext http,
            CancellationToken cancellationToken) =>
        {
            var invalid = Validation.Validate(request, http);
            if (invalid is not null)
            {
                return invalid;
            }

            return Results.Ok(await contacts.UpdateAsync(id, request, principal.RequireUserId(), cancellationToken));
        })
        .WithSummary("Update a contact")
        .RequireAuthorization(RolePermissions.Policy(Permission.ContactsWrite))
        .RequireRateLimiting(RateLimitingExtensions.WritePolicy)
        .Produces<ContactResponse>()
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/{id:guid}", async (
            Guid id,
            ClaimsPrincipal principal,
            ContactService contacts,
            CancellationToken cancellationToken) =>
        {
            await contacts.DeleteAsync(id, principal.RequireUserId(), cancellationToken);
            return Results.NoContent();
        })
        .WithSummary("Delete a contact")
        .RequireAuthorization(RolePermissions.Policy(Permission.ContactsWrite))
        .RequireRateLimiting(RateLimitingExtensions.WritePolicy)
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }
}
