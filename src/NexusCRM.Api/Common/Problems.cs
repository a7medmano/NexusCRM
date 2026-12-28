using Microsoft.AspNetCore.Mvc;

namespace NexusCRM.Api.Common;

/// <summary>Builds the problem-details responses the contract documents, with a stable code.</summary>
public static class Problems
{
    public static IResult Create(HttpContext http, int status, string code, string detail)
    {
        http.Items[ProblemCodes.ItemKey] = code;

        return Results.Problem(
            statusCode: status,
            title: TitleFor(code),
            detail: detail,
            type: ProblemCodes.Type(code));
    }

    public static string TitleFor(string code) => code switch
    {
        ProblemCodes.ValidationFailed => "One or more validation errors occurred.",
        ProblemCodes.InvalidCredentials => "Invalid credentials",
        ProblemCodes.AccountDisabled => "This account is disabled",
        ProblemCodes.DuplicateEmail => "Email already registered",
        ProblemCodes.DuplicateSlug => "Workspace handle already taken",
        ProblemCodes.InvalidSlug => "Invalid workspace handle",
        ProblemCodes.Unauthorized => "Authentication required",
        ProblemCodes.TokenExpired => "Access token expired",
        ProblemCodes.InvalidToken => "Invalid or expired token",
        ProblemCodes.Forbidden => "Not allowed",
        ProblemCodes.NotFound => "Resource not found",
        ProblemCodes.TenantMismatch => "Tenant mismatch",
        ProblemCodes.LastOwner => "The workspace must keep an owner",
        ProblemCodes.InvalidAmount => "Invalid amount",
        ProblemCodes.UnsupportedCurrency => "Unsupported currency",
        ProblemCodes.DealClosed => "This deal is closed",
        ProblemCodes.Conflict => "The request conflicts with the current state",
        ProblemCodes.IdempotencyKeyRequired => "Idempotency-Key header required",
        ProblemCodes.IdempotencyKeyReuse => "Idempotency key reused with a different request",
        ProblemCodes.RateLimited => "Too many requests",
        _ => "Request could not be completed",
    };
}
