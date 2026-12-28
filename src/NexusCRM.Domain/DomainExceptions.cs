namespace NexusCRM.Domain;

/// <summary>Stable codes a client branches on. The English message is for humans only.</summary>
public static class DomainErrorCodes
{
    public const string ValidationFailed = "validation-failed";
    public const string InvalidSlug = "invalid-slug";
    public const string DuplicateEmail = "duplicate-email";
    public const string DuplicateSlug = "duplicate-slug";
    public const string NotFound = "not-found";
    public const string Forbidden = "forbidden";
    public const string Conflict = "conflict";
    public const string LastOwner = "last-owner";
    public const string DealClosed = "deal-closed";
    public const string InvalidAmount = "invalid-amount";
    public const string UnsupportedCurrency = "unsupported-currency";
    public const string InvalidCredentials = "invalid-credentials";
    public const string AccountDisabled = "account-disabled";
    public const string TenantMismatch = "tenant-mismatch";
}

/// <summary>
/// A rule the domain refuses to break. Carrying the code on the exception is what lets the API
/// answer 400/404/409 without a translation table of exception types.
/// </summary>
public abstract class DomainException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

public sealed class DomainValidationException(string code, string message) : DomainException(code, message);

public sealed class DomainNotFoundException(string code, string message) : DomainException(code, message);

public sealed class DomainConflictException(string code, string message) : DomainException(code, message);

public sealed class DomainForbiddenException(string code, string message) : DomainException(code, message);

public sealed class DomainUnauthorizedException(string code, string message) : DomainException(code, message);
