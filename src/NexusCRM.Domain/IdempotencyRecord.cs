namespace NexusCRM.Domain;

/// <summary>
/// The memory of a write: what key was used, what was sent, and what came back. A retry with the
/// same key and the same body replays the stored answer instead of creating a second deal;
/// the same key with a different body is a client bug and gets a 409.
/// </summary>
public sealed class IdempotencyRecord : AuditableEntity, ITenantScoped
{
    public const int KeyMaxLength = 128;

    private IdempotencyRecord()
    {
    }

    public Guid TenantId { get; set; }

    public string Key { get; private set; } = string.Empty;

    /// <summary>SHA-256 of the request body, so "same key, different request" is detectable.</summary>
    public string RequestHash { get; private set; } = string.Empty;

    /// <summary>0 while the first request is still running.</summary>
    public int StatusCode { get; private set; }

    public string? ResponseBody { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public bool IsComplete => StatusCode > 0;

    public bool IsExpired(DateTimeOffset now) => ExpiresAt <= now;

    public static IdempotencyRecord Begin(Guid tenantId, string key, string requestHash, DateTimeOffset now, TimeSpan lifetime)
    {
        var trimmedKey = (key ?? string.Empty).Trim();
        if (trimmedKey.Length is 0 or > KeyMaxLength)
        {
            throw new DomainValidationException(
                DomainErrorCodes.ValidationFailed,
                $"An Idempotency-Key must be between 1 and {KeyMaxLength} characters.");
        }

        return new IdempotencyRecord
        {
            TenantId = tenantId,
            Key = trimmedKey,
            RequestHash = requestHash,
            ExpiresAt = now.Add(lifetime),
        };
    }

    public void Complete(int statusCode, string responseBody, DateTimeOffset now)
    {
        StatusCode = statusCode;
        ResponseBody = responseBody;
        UpdatedAt = now;
    }

    public bool Matches(string requestHash) =>
        string.Equals(RequestHash, requestHash, StringComparison.Ordinal);
}
