using NexusCRM.Domain;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace NexusCRM.Api.Common;

/// <summary>
/// Last line of defence: turns an exception into a problem-details response. Domain rules keep
/// their own status (400/403/404/409); anything else is a 500 whose stack trace and SQL text
/// stay in the logs and never reach the response body.
/// </summary>
public sealed class GlobalExceptionHandler(
    IProblemDetailsService problemDetails,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        // A body that cannot be read (wrong JSON type, unknown enum value) is the caller's
        // problem: 400 with a code, not a 500 that hides what went wrong.
        if (exception is BadHttpRequestException or System.Text.Json.JsonException)
        {
            httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
            httpContext.Items[ProblemCodes.ItemKey] = ProblemCodes.ValidationFailed;

            return await problemDetails.TryWriteAsync(new ProblemDetailsContext
            {
                HttpContext = httpContext,
                ProblemDetails = new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "The request body could not be read.",
                    Type = ProblemCodes.Type(ProblemCodes.ValidationFailed),
                    Detail = "Check field types and enum values; enums are strings such as \"Qualified\" or \"Won\".",
                },
            });
        }

        if (exception is DomainException domainException)
        {
            var status = StatusFor(domainException);
            httpContext.Response.StatusCode = status;
            httpContext.Items[ProblemCodes.ItemKey] = domainException.Code;

            return await problemDetails.TryWriteAsync(new ProblemDetailsContext
            {
                HttpContext = httpContext,
                ProblemDetails = new ProblemDetails
                {
                    Status = status,
                    Title = Problems.TitleFor(domainException.Code),
                    Type = ProblemCodes.Type(domainException.Code),
                    Detail = domainException.Message,
                },
            });
        }

        logger.LogError(
            exception,
            "Unhandled exception for {Method} {Path} (correlation {CorrelationId})",
            httpContext.Request.Method,
            httpContext.Request.Path,
            httpContext.TraceIdentifier);

        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;
        httpContext.Items[ProblemCodes.ItemKey] = ProblemCodes.Internal;

        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "An unexpected error occurred.",
                Type = ProblemCodes.Type(ProblemCodes.Internal),
                Detail = "The request could not be completed. Quote the traceId when reporting this.",
            },
        });
    }

    /// <summary>
    /// The domain says what kind of rule was broken; the API decides what that means over HTTP.
    /// Keeping the mapping here means a service never invents a status code.
    /// </summary>
    private static int StatusFor(DomainException exception) => exception switch
    {
        DomainUnauthorizedException => StatusCodes.Status401Unauthorized,
        DomainNotFoundException => StatusCodes.Status404NotFound,
        DomainForbiddenException => StatusCodes.Status403Forbidden,
        DomainConflictException => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status400BadRequest,
    };
}
