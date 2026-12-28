namespace NexusCRM.Domain;

/// <summary>
/// One normalisation rule for every email in the system. Logins compare the normalised value,
/// so "Ahmed@Example.com " and "ahmed@example.com" are the same account instead of two.
/// </summary>
public static class EmailAddress
{
    public const int MaxLength = 254;

    public static bool TryNormalise(string? value, out string normalised)
    {
        normalised = string.Empty;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var candidate = value.Trim().ToLowerInvariant();
        if (candidate.Length > MaxLength)
        {
            return false;
        }

        var at = candidate.IndexOf('@', StringComparison.Ordinal);
        if (at <= 0 || at != candidate.LastIndexOf('@') || at == candidate.Length - 1)
        {
            return false;
        }

        var domain = candidate[(at + 1)..];
        if (!domain.Contains('.', StringComparison.Ordinal) || domain.StartsWith('.') || domain.EndsWith('.'))
        {
            return false;
        }

        if (candidate.Contains(' ', StringComparison.Ordinal) || candidate.Contains('\t', StringComparison.Ordinal))
        {
            return false;
        }

        normalised = candidate;
        return true;
    }

    public static string Normalise(string value) =>
        TryNormalise(value, out var normalised)
            ? normalised
            : throw new DomainValidationException(DomainErrorCodes.ValidationFailed, "That email address is not valid.");
}
