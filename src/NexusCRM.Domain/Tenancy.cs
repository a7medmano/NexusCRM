namespace NexusCRM.Domain;

/// <summary>
/// Marks a row that belongs to exactly one tenant. The persistence layer applies a global query
/// filter for every implementation of this interface, which is what makes tenant isolation a
/// property of the data access layer instead of a where clause somebody has to remember.
/// </summary>
public interface ITenantScoped
{
    Guid TenantId { get; set; }
}

/// <summary>A customer company using the product. Everything else hangs off a tenant.</summary>
public sealed class Tenant : AuditableEntity
{
    public const int NameMaxLength = 120;
    public const int SlugMaxLength = 40;

    private Tenant()
    {
    }

    public string Name { get; private set; } = string.Empty;

    /// <summary>URL-safe handle, unique across the platform, used in links and support.</summary>
    public string Slug { get; private set; } = string.Empty;

    public TenantPlan Plan { get; private set; } = TenantPlan.Free;

    public static Tenant Create(string name, string slug, TenantPlan plan = TenantPlan.Free)
    {
        var trimmedName = (name ?? string.Empty).Trim();
        if (trimmedName.Length is 0 or > NameMaxLength)
        {
            throw new DomainValidationException(
                DomainErrorCodes.ValidationFailed,
                $"The tenant name must be between 1 and {NameMaxLength} characters.");
        }

        if (!TenantSlug.IsValid(slug))
        {
            throw new DomainValidationException(
                DomainErrorCodes.InvalidSlug,
                $"The tenant slug must be {TenantSlug.MinLength}-{TenantSlug.MaxLength} lowercase letters, digits or hyphens, and start with a letter.");
        }

        return new Tenant
        {
            Name = trimmedName,
            Slug = TenantSlug.Normalise(slug),
            Plan = plan,
        };
    }

    public void Rename(string name)
    {
        var trimmedName = (name ?? string.Empty).Trim();
        if (trimmedName.Length is 0 or > NameMaxLength)
        {
            throw new DomainValidationException(
                DomainErrorCodes.ValidationFailed,
                $"The tenant name must be between 1 and {NameMaxLength} characters.");
        }

        Name = trimmedName;
    }

    public void ChangePlan(TenantPlan plan) => Plan = plan;
}

public enum TenantPlan
{
    Free = 1,
    Pro = 2,
}
