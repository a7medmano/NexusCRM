using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NexusCRM.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;

namespace NexusCRM.Infrastructure.Security;

public static class JwtAuthenticationExtensions
{
    public const string TenantClaim = "tenant_id";

    /// <summary>
    /// Wires bearer authentication. The tenant for the request is taken from the validated
    /// token here, once, before any endpoint runs: the tenant context is never filled from
    /// anything a client can set independently of the signature.
    /// </summary>
    public static IServiceCollection AddJwtAuthentication(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var section = configuration.GetSection(JwtOptions.SectionName);
        var options = section.Get<JwtOptions>() ?? new JwtOptions();

        var signingKey = options.SigningKey;
        if (string.IsNullOrWhiteSpace(signingKey) || signingKey.Length < JwtOptions.MinimumSigningKeyLength)
        {
            if (environment.IsProduction())
            {
                throw new InvalidOperationException(
                    "Jwt:SigningKey is missing or shorter than " +
                    $"{JwtOptions.MinimumSigningKeyLength} characters. Set Jwt__SigningKey (see .env.example).");
            }

            // Development and test only: an ephemeral key keeps the app runnable without a
            // secret on disk. Tokens do not survive a restart, which is the correct trade-off.
            signingKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
        }

        services.Configure<JwtOptions>(configured =>
        {
            configured.Issuer = options.Issuer;
            configured.Audience = options.Audience;
            configured.SigningKey = signingKey;
            configured.AccessTokenMinutes = options.AccessTokenMinutes;
            configured.RefreshTokenDays = options.RefreshTokenDays;
        });

        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(bearer =>
            {
                // The token carries short claim names ("sub", "role", "tenant_id"). The default
                // inbound mapping rewrites them to long WS-Federation URIs before any policy
                // runs, which silently defeats every role check: the token is valid, the role is
                // in it, and the request still gets a 403. Mapping stays off.
                bearer.MapInboundClaims = false;

                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = options.Issuer,
                    ValidateAudience = true,
                    ValidAudience = options.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    RoleClaimType = "role",
                    NameClaimType = "sub",
                };

                bearer.Events = new JwtBearerEvents
                {
                    // The tenant is bound to the request here and nowhere else.
                    OnTokenValidated = context =>
                    {
                        var tenantClaim = context.Principal?.FindFirst(TenantClaim)?.Value;
                        if (!Guid.TryParse(tenantClaim, out var tenantId) || tenantId == Guid.Empty)
                        {
                            context.Fail("The access token does not name a tenant.");
                            return Task.CompletedTask;
                        }

                        var tenantContext = context.HttpContext.RequestServices.GetRequiredService<TenantContext>();
                        tenantContext.SetTenant(tenantId);
                        return Task.CompletedTask;
                    },

                    // 401s are problem details too, so a client can tell "expired" from
                    // "never authenticated" (docs/api-contract.md section 3.1).
                    OnChallenge = async context =>
                    {
                        context.HandleResponse();
                        var expired = context.AuthenticateFailure is SecurityTokenExpiredException;

                        await WriteProblemAsync(
                            context.HttpContext,
                            StatusCodes.Status401Unauthorized,
                            expired ? "token-expired" : "unauthorized",
                            expired ? "Access token expired" : "Authentication required",
                            expired
                                ? "The access token has expired; refresh it and replay the request."
                                : "This endpoint requires a valid bearer token.");
                    },

                    OnForbidden = async context =>
                    {
                        await WriteProblemAsync(
                            context.HttpContext,
                            StatusCodes.Status403Forbidden,
                            "forbidden",
                            "Not allowed",
                            "Your role does not grant the permission this endpoint requires.");
                    },
                };
            });

        return services;
    }

    /// <summary>
    /// Writes the problem-details body the contract documents. The body is serialised by hand
    /// because WriteAsJsonAsync stamps application/json over the content type, and a client that
    /// switches on application/problem+json would miss every 401/403.
    /// </summary>
    private static Task WriteProblemAsync(HttpContext context, int status, string code, string title, string detail)
    {
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/problem+json";

        var body = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["type"] = $"urn:nexuscrm:error:{code}",
            ["title"] = title,
            ["status"] = status,
            ["detail"] = detail,
            ["instance"] = context.Request.Path.Value,
            ["code"] = code,
            ["traceId"] = context.TraceIdentifier,
        });

        return context.Response.WriteAsync(body);
    }
}
