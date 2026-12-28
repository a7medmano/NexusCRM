using System.ComponentModel.DataAnnotations;
using NexusCRM.Domain;

namespace NexusCRM.Api.Contracts;

public sealed record CreateContactRequest
{
    [Required, StringLength(Contact.NameMaxLength, MinimumLength = 2)]
    public string FullName { get; init; } = string.Empty;

    [Required, EmailAddress, StringLength(EmailAddress.MaxLength)]
    public string Email { get; init; } = string.Empty;

    [StringLength(32)]
    public string? Phone { get; init; }

    [StringLength(Contact.CompanyMaxLength)]
    public string? Company { get; init; }

    [StringLength(Contact.CompanyMaxLength)]
    public string? JobTitle { get; init; }

    [StringLength(Contact.NotesMaxLength)]
    public string? Notes { get; init; }

    /// <summary>Defaults to the caller. Must be an active user of the same tenant.</summary>
    public Guid? OwnerUserId { get; init; }
}

public sealed record UpdateContactRequest
{
    [Required, StringLength(Contact.NameMaxLength, MinimumLength = 2)]
    public string FullName { get; init; } = string.Empty;

    [Required, EmailAddress, StringLength(EmailAddress.MaxLength)]
    public string Email { get; init; } = string.Empty;

    [StringLength(32)]
    public string? Phone { get; init; }

    [StringLength(Contact.CompanyMaxLength)]
    public string? Company { get; init; }

    [StringLength(Contact.CompanyMaxLength)]
    public string? JobTitle { get; init; }

    [StringLength(Contact.NotesMaxLength)]
    public string? Notes { get; init; }

    public ContactStatus? Status { get; init; }

    public Guid? OwnerUserId { get; init; }
}

public sealed record ContactResponse(
    Guid Id,
    string FullName,
    string Email,
    string? Phone,
    string? Company,
    string? JobTitle,
    ContactStatus Status,
    Guid OwnerUserId,
    string? Notes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);
