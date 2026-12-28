using System.Globalization;

namespace NexusCRM.Domain;

/// <summary>
/// Deal amounts are integers in the currency's minor unit (piastres, cents). No double and no
/// decimal in the transport: a pipeline total is a sum of integers or it is wrong.
/// Formatting to "1,250.00" happens at the edge, once.
/// </summary>
public static class Money
{
    /// <summary>Ten billion major units. Well past any CRM deal, and far from long overflow when summed.</summary>
    public const long MaxAmountMinor = 1_000_000_000_00;

    public static readonly string[] SupportedCurrencies = ["EGP", "USD", "EUR", "SAR", "AED"];

    public static void EnsureValid(long amountMinor)
    {
        if (amountMinor <= 0 || amountMinor > MaxAmountMinor)
        {
            throw new DomainValidationException(
                DomainErrorCodes.InvalidAmount,
                $"The amount must be between 1 and {MaxAmountMinor} minor units.");
        }
    }

    public static string EnsureCurrency(string? currency)
    {
        var normalised = (currency ?? string.Empty).Trim().ToUpperInvariant();
        if (!SupportedCurrencies.Contains(normalised, StringComparer.Ordinal))
        {
            throw new DomainValidationException(
                DomainErrorCodes.UnsupportedCurrency,
                $"Supported currencies: {string.Join(", ", SupportedCurrencies)}.");
        }

        return normalised;
    }

    /// <summary>125000 minor units of EGP becomes "1,250.00 EGP" - invariant grouping, no culture surprises.</summary>
    public static string Format(long amountMinor, string currency) =>
        string.Create(CultureInfo.InvariantCulture, $"{amountMinor / 100m:N2} {currency}");
}
