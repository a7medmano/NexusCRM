namespace NexusCRM.Api.Common;

/// <summary>
/// Stable error identifiers. A client branches on the <c>code</c> extension (or the suffix of
/// <c>type</c>), never on the English <c>detail</c> text. See docs/api-contract.md section 3.
/// </summary>
public static class ProblemCodes
{
    /// <summary>HttpContext.Items key carrying the code for the problem-details customiser.</summary>
    public const string ItemKey = "nexuscrm.problem-code";

    // Request shape
    public const string ValidationFailed = "validation-failed";
    public const string Unauthorized = "unauthorized";
    public const string TokenExpired = "token-expired";
    public const string InvalidToken = "invalid-token";
    public const string Forbidden = "forbidden";
    public const string NotFound = "not-found";
    public const string RateLimited = "rate-limited";
    public const string Internal = "internal";

    // Identity
    public const string InvalidCredentials = "invalid-credentials";
    public const string AccountDisabled = "account-disabled";
    public const string DuplicateEmail = "duplicate-email";
    public const string DuplicateSlug = "duplicate-slug";
    public const string InvalidSlug = "invalid-slug";

    // Tenancy and roles
    public const string TenantMismatch = "tenant-mismatch";
    public const string LastOwner = "last-owner";

    // CRM rules
    public const string InvalidAmount = "invalid-amount";
    public const string UnsupportedCurrency = "unsupported-currency";
    public const string DealClosed = "deal-closed";
    public const string Conflict = "conflict";

    // Idempotency
    public const string IdempotencyKeyRequired = "idempotency-key-required";
    public const string IdempotencyKeyReuse = "idempotency-key-reuse";

    /// <summary>URN form of an error code: stable, and it cannot 404 like a guessed URL.</summary>
    public static string Type(string code) => $"urn:nexuscrm:error:{code}";
}
