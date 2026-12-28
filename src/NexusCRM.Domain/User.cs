namespace NexusCRM.Domain;

/// <summary>
/// A person who signs in. One account belongs to exactly one tenant: this product is sold to
/// companies, and a person who needs two companies has two accounts. That is a deliberate
/// trade-off (docs/architecture.md D2) - it keeps every token single-tenant, so no request can
/// ever be half way between two tenants.
/// </summary>
public sealed class User : AuditableEntity, ITenantScoped
{
    public const int FullNameMaxLength = 120;

    private User()
    {
    }

    public Guid TenantId { get; set; }

    /// <summary>Stored normalised (trimmed, lowercase). Unique across the platform.</summary>
    public string Email { get; private set; } = string.Empty;

    public string PasswordHash { get; private set; } = string.Empty;

    public string FullName { get; private set; } = string.Empty;

    public UserRole Role { get; private set; }

    public bool IsActive { get; private set; } = true;

    public DateTimeOffset? LastLoginAt { get; private set; }

    public static User Create(Guid tenantId, string email, string passwordHash, string fullName, UserRole role)
    {
        if (tenantId == Guid.Empty)
        {
            throw new DomainValidationException(DomainErrorCodes.ValidationFailed, "A user must belong to a tenant.");
        }

        if (string.IsNullOrWhiteSpace(passwordHash))
        {
            throw new DomainValidationException(DomainErrorCodes.ValidationFailed, "A password hash is required.");
        }

        return new User
        {
            TenantId = tenantId,
            Email = EmailAddress.Normalise(email),
            PasswordHash = passwordHash,
            FullName = NormaliseName(fullName),
            Role = role,
            IsActive = true,
        };
    }

    public void ChangeRole(UserRole role) => Role = role;

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;

    public void ChangePasswordHash(string passwordHash)
    {
        if (string.IsNullOrWhiteSpace(passwordHash))
        {
            throw new DomainValidationException(DomainErrorCodes.ValidationFailed, "A password hash is required.");
        }

        PasswordHash = passwordHash;
    }

    public void RecordLogin(DateTimeOffset at) => LastLoginAt = at;

    /// <summary>The one rule for a display name, so "  Ahmed   Sobhi " is stored the same way everywhere.</summary>
    public static string NormaliseName(string? fullName)
    {
        var collapsed = string.Join(' ', (fullName ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (collapsed.Length is 0 or > FullNameMaxLength)
        {
            throw new DomainValidationException(
                DomainErrorCodes.ValidationFailed,
                $"The full name must be between 1 and {FullNameMaxLength} characters.");
        }

        return collapsed;
    }
}
