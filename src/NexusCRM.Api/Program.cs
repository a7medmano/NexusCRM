using NexusCRM.Api.Application;
using NexusCRM.Api.Common;
using NexusCRM.Api.Endpoints;
using NexusCRM.Infrastructure.Jobs;
using NexusCRM.Infrastructure.Persistence;
using NexusCRM.Infrastructure.Security;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------------------
// Cross-cutting services
// ---------------------------------------------------------------------------

// Every error leaves as RFC 7807 with a stable `code` and the request's traceId.
builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = context =>
    {
        var http = context.HttpContext;
        context.ProblemDetails.Instance ??= http.Request.Path;
        context.ProblemDetails.Extensions["traceId"] = http.TraceIdentifier;

        if (http.Items.TryGetValue(ProblemCodes.ItemKey, out var value) && value is string code)
        {
            context.ProblemDetails.Extensions["code"] = code;
        }
    };
});
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

// Enums travel as strings in both directions: the contract says "Negotiation", not 4.
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));

builder.Services.AddOpenApi("v1");
builder.Services.AddPersistence(builder.Configuration);
builder.Services.AddJwtAuthentication(builder.Configuration, builder.Environment);
builder.Services.AddPermissionPolicies();
builder.Services.AddApiRateLimiting(builder.Configuration);
builder.Services.AddSpaCors(builder.Configuration);

// Redis-backed cache and job queue, with in-process equivalents when no Redis is configured.
builder.Services.AddBackgroundProcessing(builder.Configuration);

// Application services (one per use case) and the token issuer.
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<TenantService>();
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<ContactService>();
builder.Services.AddScoped<DealService>();
builder.Services.AddScoped<ActivityService>();
builder.Services.AddScoped<ReportService>();
builder.Services.AddScoped<JobService>();
builder.Services.AddScoped<AuditService>();
builder.Services.AddScoped<TokenService>();

builder.Services
    .AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database", HealthStatus.Unhealthy, tags: ["ready"]);

// The rate limiter partitions on the client address. Behind a reverse proxy every request
// arrives from the proxy, so the real address has to be restored from X-Forwarded-For - but
// only for proxies we name. With no configured proxy the header is ignored, which is the safe
// default: a client cannot spoof its own address to escape the limiter.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 1;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();

    foreach (var proxy in builder.Configuration.GetSection("Proxy:KnownProxies").Get<string[]>() ?? [])
    {
        if (System.Net.IPAddress.TryParse(proxy, out var address))
        {
            options.KnownProxies.Add(address);
        }
    }
});

var app = builder.Build();

// ---------------------------------------------------------------------------
// Pipeline (order matters: correlation id first so errors and logs carry it)
// ---------------------------------------------------------------------------
app.UseForwardedHeaders();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseExceptionHandler();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

// Someone who lands on the bare host - from the README, the portfolio, or a link pasted into a
// chat - should see what this is and where the reference lives, not a 404 with an empty body.
// The page is a static file in wwwroot and is served before the rate limiter on purpose: a page
// hit is not API traffic, and a few visitors arriving together should not get a 429.
app.UseDefaultFiles();
app.UseStaticFiles();

app.UseCors(CorsPolicies.Spa);
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// ---------------------------------------------------------------------------
// Endpoints
// ---------------------------------------------------------------------------
app.MapAuthEndpoints();
app.MapTenantEndpoints();
app.MapUserEndpoints();
app.MapContactEndpoints();
app.MapDealEndpoints();
app.MapActivityEndpoints();
app.MapReportEndpoints();
app.MapJobEndpoints();
app.MapAuditEndpoints();
app.MapHealthEndpoints();
app.MapOpenApi();

// Human-readable API reference generated from the OpenAPI document. Served in every
// environment on purpose: this is a public demo API, and a reviewer who lands on the host
// should be able to read and try the endpoints without cloning anything. The document is
// already public at /openapi/v1.json, so the UI exposes nothing new.
app.MapScalarApiReference();

// Migrate and seed on startup when the environment asks for it (docker compose and the
// deployment do).
using (var scope = app.Services.CreateScope())
{
    var seeder = scope.ServiceProvider.GetRequiredService<DatabaseSeeder>();
    await seeder.RunAsync();
}

app.Run();

/// <summary>Entry point marker used by the integration test host (WebApplicationFactory).</summary>
public partial class Program;
