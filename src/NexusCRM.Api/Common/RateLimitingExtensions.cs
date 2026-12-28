using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace NexusCRM.Api.Common;

public static class RateLimitingExtensions
{
    /// <summary>Sign-in, register, refresh: the brute-force surface.</summary>
    public const string AuthPolicy = "auth";

    /// <summary>Anything that writes to the ledger.</summary>
    public const string WritePolicy = "write";

    /// <summary>Reads. Generous, but still bounded: an open demo should not be a free load generator.</summary>
    public const string ReadPolicy = "read";

    public static IServiceCollection AddApiRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            AddFixedWindow(options, AuthPolicy, "RateLimit:AuthPermitPerMinute", 10);
            AddFixedWindow(options, WritePolicy, "RateLimit:WritePermitPerMinute", 60);
            AddFixedWindow(options, ReadPolicy, "RateLimit:ReadPermitPerMinute", 300);

            options.OnRejected = (context, _) =>
            {
                context.HttpContext.Response.Headers.RetryAfter = "60";
                return ValueTask.CompletedTask;
            };
        });

        return services;
    }

    private static void AddFixedWindow(RateLimiterOptions options, string policy, string configurationKey, int fallback)
    {
        options.AddPolicy(policy, httpContext => RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                // Read per request, not at registration: a test host or a late configuration
                // source must be able to change the limit after the service is registered.
                PermitLimit = httpContext.RequestServices
                    .GetRequiredService<IConfiguration>()
                    .GetValue(configurationKey, fallback),
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true,
            }));
    }
}
