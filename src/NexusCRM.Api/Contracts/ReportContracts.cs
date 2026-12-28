using NexusCRM.Domain;

namespace NexusCRM.Api.Contracts;

/// <summary>
/// The pipeline report. Totals are integers in the currency's minor unit, grouped per currency:
/// adding EGP to USD is not a number, so the report never does it.
/// </summary>
public sealed record PipelineReportResponse(
    DateTimeOffset GeneratedAt,
    bool ServedFromCache,
    int OpenDealCount,
    int WonDealCount,
    int LostDealCount,
    int OverdueActivityCount,
    IReadOnlyList<CurrencyTotal> Totals,
    IReadOnlyList<StageTotal> Stages);

public sealed record CurrencyTotal(
    string Currency,
    long OpenAmountMinor,
    long WonAmountMinor,
    string OpenAmountFormatted,
    string WonAmountFormatted);

public sealed record StageTotal(
    DealStage Stage,
    string Currency,
    int DealCount,
    long AmountMinor,
    string AmountFormatted);
