namespace NexusCRM.Domain;

/// <summary>
/// A refresh token, stored only as a SHA-256 hash: a database leak does not leak sessions.
/// Tokens are tenant-scoped like everything else, and rotating one revokes the old row.
/// </summary>
public sealed class RefreshToken : AuditableEntity, ITenantScoped
{
    private RefreshToken()
    {
    }

    public Guid TenantId { get; set; }

    public Guid UserId { get; private set; }

    public string TokenHash { get; private set; } = string.Empty;

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public bool IsActive(DateTimeOffset now) => RevokedAt is null && ExpiresAt > now;

    public static RefreshToken Issue(Guid tenantId, Guid userId, string tokenHash, DateTimeOffset expiresAt)
    {
        if (string.IsNullOrWhiteSpace(tokenHash))
        {
            throw new DomainValidationException(DomainErrorCodes.ValidationFailed, "A token hash is required.");
        }

        return new RefreshToken
        {
            TenantId = tenantId,
            UserId = userId,
            TokenHash = tokenHash,
            ExpiresAt = expiresAt,
        };
    }

    public void Revoke(DateTimeOffset at) => RevokedAt ??= at;
}
