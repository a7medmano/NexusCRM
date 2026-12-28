using System.Security.Cryptography;
using System.Text;
using NexusCRM.Domain;
using NexusCRM.Infrastructure.Persistence;
using NexusCRM.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace NexusCRM.Api.Common;

/// <summary>
/// Endpoint filter for the writes that must not happen twice: creating a contact, creating a
/// deal, moving a deal's stage.
///
/// The rule is simple and visible to the client:
///   * no Idempotency-Key header  -> 400, because a retry after a timeout would duplicate;
///   * the same key, same body    -> the stored response is replayed, with
///                                   <c>Idempotent-Replay: true</c> and no second write;
///   * the same key, other body   -> 409, because that is a client bug, not a retry.
///
/// The record is tenant-scoped like everything else, so one workspace's keys cannot collide with
/// another's.
/// </summary>
public sealed class IdempotencyFilter(TimeProvider timeProvider) : IEndpointFilter
{
    public const string HeaderName = "Idempotency-Key";
    public const string ReplayHeaderName = "Idempotent-Replay";

    private static readonly TimeSpan RecordLifetime = TimeSpan.FromHours(24);

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var tenantContext = http.RequestServices.GetRequiredService<TenantContext>();

        if (tenantContext.TenantId is null)
        {
            // Unauthenticated: let the authorization layer answer, which is a 401, not a 400.
            return await next(context);
        }

        var key = http.Request.Headers[HeaderName].ToString();
        if (string.IsNullOrWhiteSpace(key))
        {
            return Problems.Create(
                http,
                StatusCodes.Status400BadRequest,
                ProblemCodes.IdempotencyKeyRequired,
                $"Send an {HeaderName} header so a retry cannot create a second record.");
        }

        var requestHash = await HashBodyAsync(http.Request);
        var dbContext = http.RequestServices.GetRequiredService<AppDbContext>();
        var tenantId = tenantContext.RequireTenantId();
        var now = timeProvider.GetUtcNow();

        var existing = await dbContext.IdempotencyRecords
            .SingleOrDefaultAsync(record => record.Key == key.Trim(), http.RequestAborted);

        if (existing is not null)
        {
            if (!existing.Matches(requestHash))
            {
                return Problems.Create(
                    http,
                    StatusCodes.Status409Conflict,
                    ProblemCodes.IdempotencyKeyReuse,
                    "This Idempotency-Key was already used for a different request body.");
            }

            if (!existing.IsComplete)
            {
                return Problems.Create(
                    http,
                    StatusCodes.Status409Conflict,
                    ProblemCodes.IdempotencyKeyReuse,
                    "A request with this Idempotency-Key is still in progress.");
            }

            http.Response.Headers[ReplayHeaderName] = "true";
            return new CapturedResult(
                existing.StatusCode,
                existing.ResponseBody ?? string.Empty,
                "application/json");
        }

        var record = IdempotencyRecord.Begin(tenantId, key, requestHash, now, RecordLifetime);
        dbContext.IdempotencyRecords.Add(record);

        try
        {
            await dbContext.SaveChangesAsync(http.RequestAborted);
        }
        catch (DbUpdateException)
        {
            // Two requests with the same key raced; the unique index picked a winner.
            return Problems.Create(
                http,
                StatusCodes.Status409Conflict,
                ProblemCodes.IdempotencyKeyReuse,
                "A request with this Idempotency-Key is already in progress.");
        }

        var result = await next(context);

        if (result is not IResult endpointResult)
        {
            // Every critical write in this API returns an IResult, so this is a guard rather
            // than a path: an unexpected shape is stored as an empty 200 instead of failing the
            // write that already happened.
            record.Complete(StatusCodes.Status200OK, "{}", timeProvider.GetUtcNow());
            await dbContext.SaveChangesAsync(http.RequestAborted);
            return result;
        }

        // Run the endpoint into a buffer so the exact response can be stored and replayed.
        var originalBody = http.Response.Body;
        using var buffer = new MemoryStream();
        http.Response.Body = buffer;
        try
        {
            await endpointResult.ExecuteAsync(http);
        }
        finally
        {
            http.Response.Body = originalBody;
        }

        var capturedBody = Encoding.UTF8.GetString(buffer.ToArray());
        var contentType = http.Response.ContentType ?? "application/json";

        record.Complete(http.Response.StatusCode, capturedBody, timeProvider.GetUtcNow());
        await dbContext.SaveChangesAsync(http.RequestAborted);

        return new CapturedResult(http.Response.StatusCode, capturedBody, contentType);
    }

    private static async Task<string> HashBodyAsync(HttpRequest request)
    {
        request.EnableBuffering();
        using var reader = new StreamReader(request.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
        var body = await reader.ReadToEndAsync();
        request.Body.Position = 0;

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body))).ToLowerInvariant();
    }

    /// <summary>Writes a response that was already produced once, without running the handler again.</summary>
    private sealed class CapturedResult(int statusCode, string body, string contentType) : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.StatusCode = statusCode;
            httpContext.Response.ContentType = contentType;
            return httpContext.Response.WriteAsync(body);
        }
    }
}
