using System.Text;

namespace NexusCRM.Domain;

/// <summary>
/// Tenant handles. A slug ends up in URLs and in support conversations, so it is restricted to
/// one shape and validated in exactly one place.
/// </summary>
public static class TenantSlug
{
    public const int MinLength = 3;
    public const int MaxLength = 40;

    public static bool IsValid(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var slug = value.Trim();
        if (slug.Length is < MinLength or > MaxLength)
        {
            return false;
        }

        if (!char.IsAsciiLetterLower(slug[0]))
        {
            return false;
        }

        foreach (var character in slug)
        {
            var allowed = char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '-';
            if (!allowed)
            {
                return false;
            }
        }

        return !slug.EndsWith('-');
    }

    /// <summary>Turns a company name into a candidate slug; uniqueness is still the database's job.</summary>
    public static string Normalise(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value.Trim().ToLowerInvariant())
        {
            if (char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character))
            {
                builder.Append(character);
            }
            else if (builder.Length > 0 && builder[^1] != '-')
            {
                builder.Append('-');
            }
        }

        var slug = builder.ToString().Trim('-');
        return slug.Length > MaxLength ? slug[..MaxLength].Trim('-') : slug;
    }

    /// <summary>Derives a valid candidate from a company name, padding short names with a suffix.</summary>
    public static string Suggest(string companyName, int suffix)
    {
        var slug = Normalise(companyName);
        if (slug.Length < MinLength)
        {
            slug = "team";
        }

        return suffix <= 0 ? slug : $"{slug}-{suffix}";
    }
}
