using System.Security.Claims;
using NexusCRM.Api.Application;
using NexusCRM.Api.Common;
using NexusCRM.Api.Contracts;

namespace NexusCRM.Api.Endpoints;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/auth")
            .WithTags("Auth")
            .RequireRateLimiting(RateLimitingExtensions.AuthPolicy);

        group.MapPost("/register", async (
            RegisterRequest request,
            AuthService auth,
            HttpContext http,
            CancellationToken cancellationToken) =>
        {
            var invalid = Validation.Validate(request, http);
            if (invalid is not null)
            {
                return invalid;
            }

            var response = await auth.RegisterAsync(request, cancellationToken);
            return Results.Created("/api/v1/auth/me", response);
        })
        .WithSummary("Create a workspace and its owner account")
        .WithDescription("The first account of a workspace is its owner. Returns an access token, a refresh token and the owner's permissions.")
        .Produces<AuthResponse>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/login", async (
            LoginRequest request,
            AuthService auth,
            HttpContext http,
            CancellationToken cancellationToken) =>
        {
            var invalid = Validation.Validate(request, http);
            if (invalid is not null)
            {
                return invalid;
            }

            return Results.Ok(await auth.LoginAsync(request, cancellationToken));
        })
        .WithSummary("Sign in with email and password")
        .Produces<AuthResponse>()
        .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPost("/refresh", async (
            RefreshRequest request,
            AuthService auth,
            HttpContext http,
            CancellationToken cancellationToken) =>
        {
            var invalid = Validation.Validate(request, http);
            if (invalid is not null)
            {
                return invalid;
            }

            return Results.Ok(await auth.RefreshAsync(request, cancellationToken));
        })
        .WithSummary("Exchange a refresh token for a new pair")
        .WithDescription("Refresh tokens rotate: the token that was used is revoked as the new one is issued.")
        .Produces<AuthResponse>()
        .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPost("/logout", async (
            RefreshRequest request,
            AuthService auth,
            HttpContext http,
            CancellationToken cancellationToken) =>
        {
            var invalid = Validation.Validate(request, http);
            if (invalid is not null)
            {
                return invalid;
            }

            await auth.LogoutAsync(request, cancellationToken);
            return Results.NoContent();
        })
        .WithSummary("Revoke a refresh token")
        .Produces(StatusCodes.Status204NoContent);

        group.MapGet("/me", async (
            ClaimsPrincipal principal,
            AuthService auth,
            CancellationToken cancellationToken) =>
            Results.Ok(await auth.ProfileAsync(principal.RequireUserId(), cancellationToken)))
        .WithSummary("The signed-in user, their workspace and their permissions")
        .RequireAuthorization()
        .Produces<UserProfileResponse>()
        .ProducesProblem(StatusCodes.Status401Unauthorized);

        return app;
    }
}
