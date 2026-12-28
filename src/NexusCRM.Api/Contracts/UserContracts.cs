using System.ComponentModel.DataAnnotations;
using NexusCRM.Domain;

namespace NexusCRM.Api.Contracts;

public sealed record CreateUserRequest
{
    [Required, EmailAddress, StringLength(EmailAddress.MaxLength)]
    public string Email { get; init; } = string.Empty;

    [Required, StringLength(128, MinimumLength = 8)]
    public string Password { get; init; } = string.Empty;

    [Required, StringLength(User.FullNameMaxLength, MinimumLength = 2)]
    public string FullName { get; init; } = string.Empty;

    [Required]
    public UserRole Role { get; init; } = UserRole.SalesRep;
}

public sealed record UpdateUserRequest
{
    public UserRole? Role { get; init; }

    public bool? IsActive { get; init; }
}

public sealed record UserResponse(
    Guid Id,
    string Email,
    string FullName,
    UserRole Role,
    bool IsActive,
    DateTimeOffset? LastLoginAt,
    DateTimeOffset CreatedAt);
