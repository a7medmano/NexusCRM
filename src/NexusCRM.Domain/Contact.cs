namespace NexusCRM.Domain;

public enum ContactStatus
{
    Lead = 1,
    Qualified = 2,
    Customer = 3,
    Archived = 4,
}

/// <summary>A person the tenant does business with. Tenant-scoped, so it is invisible to every other tenant.</summary>
public sealed class Contact : AuditableEntity, ITenantScoped
{
    public const int NameMaxLength = 120;
    public const int CompanyMaxLength = 120;
    public const int NotesMaxLength = 2000;

    private Contact()
    {
    }

    public Guid TenantId { get; set; }

    public string FullName { get; private set; } = string.Empty;

    public string Email { get; private set; } = string.Empty;

    public string? Phone { get; private set; }

    public string? Company { get; private set; }

    public string? JobTitle { get; private set; }

    public ContactStatus Status { get; private set; } = ContactStatus.Lead;

    /// <summary>The salesperson who owns the relationship. Always a user of the same tenant.</summary>
    public Guid OwnerUserId { get; private set; }

    public string? Notes { get; private set; }

    public static Contact Create(
        Guid tenantId,
        Guid ownerUserId,
        string fullName,
        string email,
        string? phone = null,
        string? company = null,
        string? jobTitle = null,
        string? notes = null)
    {
        if (tenantId == Guid.Empty)
        {
            throw new DomainValidationException(DomainErrorCodes.ValidationFailed, "A contact must belong to a tenant.");
        }

        if (ownerUserId == Guid.Empty)
        {
            throw new DomainValidationException(DomainErrorCodes.ValidationFailed, "A contact must have an owner.");
        }

        var contact = new Contact
        {
            TenantId = tenantId,
            OwnerUserId = ownerUserId,
        };

        contact.Update(fullName, email, phone, company, jobTitle, notes);
        return contact;
    }

    public void Update(
        string fullName,
        string email,
        string? phone = null,
        string? company = null,
        string? jobTitle = null,
        string? notes = null)
    {
        FullName = User.NormaliseName(fullName);
        Email = EmailAddress.Normalise(email);
        Phone = TrimToNull(phone, 32, "phone");
        Company = TrimToNull(company, CompanyMaxLength, "company");
        JobTitle = TrimToNull(jobTitle, CompanyMaxLength, "job title");
        Notes = TrimToNull(notes, NotesMaxLength, "notes");
    }

    public void ChangeStatus(ContactStatus status) => Status = status;

    public void ChangeOwner(Guid ownerUserId)
    {
        if (ownerUserId == Guid.Empty)
        {
            throw new DomainValidationException(DomainErrorCodes.ValidationFailed, "A contact must have an owner.");
        }

        OwnerUserId = ownerUserId;
    }

    private static string? TrimToNull(string? value, int maxLength, string field)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        if (trimmed.Length > maxLength)
        {
            throw new DomainValidationException(
                DomainErrorCodes.ValidationFailed,
                $"The {field} must be at most {maxLength} characters.");
        }

        return trimmed;
    }
}
