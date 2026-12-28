using System.Reflection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace NexusCRM.Api.Endpoints;

public static class HealthEndpoints
{
    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder app)
    {
        // Liveness: the process answers. It says nothing about the database on purpose, so a
        // restarting database does not get the application restarted too.
        app.MapGet("/health/live", () => Results.Ok(new { status = "Healthy" }))
            .WithTags("Health")
            .AllowAnonymous();

        // Readiness: everything the API needs to do its job, checked for real.
        app.MapHealthChecks("/health/ready", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains("ready"),
            ResponseWriter = async (context, report) =>
            {
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsJsonAsync(new
                {
                    status = report.Status.ToString(),
                    checks = report.Entries.Select(entry => new
                    {
                        name = entry.Key,
                        status = entry.Value.Status.ToString(),
                        description = entry.Value.Description,
                    }),
                    durationMs = report.TotalDuration.TotalMilliseconds,
                });
            },
        }).WithTags("Health").AllowAnonymous();

        app.MapGet("/api/v1/meta", (IHostEnvironment environment) => Results.Ok(new
        {
            name = "NexusCRM",
            version = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "1.0.0",
            environment = environment.EnvironmentName,
            multiTenant = true,
            roles = Enum.GetNames<NexusCRM.Domain.UserRole>(),
            features = new[] { "multi-tenancy", "role-based permissions", "Redis cache", "background jobs", "idempotent writes" },
            links = new
            {
                landing = "/",
                openApi = "/openapi/v1.json",
                reference = "/scalar/v1",
                health = "/health/ready",
            },
        })).WithTags("Meta").AllowAnonymous();

        return app;
    }
}
