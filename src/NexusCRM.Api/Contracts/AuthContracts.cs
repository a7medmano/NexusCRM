using System.ComponentModel.DataAnnotations;
using NexusCRM.Domain;

namespace NexusCRM.Api.Contracts;

public sealed record RegisterRequest
{
    [Required, StringLength(Tenant.NameMaxLength, MinimumLength = 2)]
    public string TenantName { get; init; } = string.Empty;

    /// <summary>Optional: derived from the tenant name when omitted.</summary>
    [StringLength(Tenant.SlugMaxLength, MinimumLength = NexusCRM.Domain.TenantSlug.MinLength)]
    [RegularExpression("^[a-z0-9-]+$", ErrorMessage = "Use lowercase letters, digits and hyphens only.")]
    public string? TenantSlug { get; init; }

    [Required, EmailAddress, StringLength(EmailAddress.MaxLength)]
    public string Email { get; init; } = string.Empty;

    [Required, StringLength(128, MinimumLength = 8)]
    public string Password { get; init; } = string.Empty;

    [Required, StringLength(User.FullNameMaxLength, MinimumLength = 2)]
    public string FullName { get; init; } = string.Empty;
}

public sealed record LoginRequest
{
    [Required, EmailAddress, StringLength(EmailAddress.MaxLength)]
    public string Email { get; init; } = string.Empty;

    [Required, StringLength(128, MinimumLength = 1)]
    public string Password { get; init; } = string.Empty;
}

public sealed record RefreshRequest
{
    [Required, StringLength(200, MinimumLength = 20)]
    public string RefreshToken { get; init; } = string.Empty;
}

public sealed record AuthResponse(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    UserProfileResponse User);

/// <summary>
/// The signed-in user, including the permissions their role grants. The client renders buttons
/// from this list instead of guessing from a role name, and the server still enforces every one.
/// </summary>
public sealed record UserProfileResponse(
    Guid Id,
    Guid TenantId,
    string TenantName,
    string TenantSlug,
    string Email,
    string FullName,
    UserRole Role,
    IReadOnlyList<string> Permissions);
