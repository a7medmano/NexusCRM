using System.ComponentModel.DataAnnotations;
using NexusCRM.Domain;

namespace NexusCRM.Api.Contracts;

public sealed record CreateDealRequest
{
    [Required, StringLength(Deal.TitleMaxLength, MinimumLength = 2)]
    public string Title { get; init; } = string.Empty;

    [Required]
    public Guid ContactId { get; init; }

    /// <summary>Minor units of the currency: 125000 is 1,250.00.</summary>
    [Range(1, Money.MaxAmountMinor)]
    public long AmountMinor { get; init; }

    [Required, StringLength(3, MinimumLength = 3)]
    public string Currency { get; init; } = "EGP";

    public DateOnly? ExpectedCloseDate { get; init; }

    /// <summary>Defaults to the caller. Must be an active user of the same tenant.</summary>
    public Guid? OwnerUserId { get; init; }
}

public sealed record UpdateDealRequest
{
    [Required, StringLength(Deal.TitleMaxLength, MinimumLength = 2)]
    public string Title { get; init; } = string.Empty;

    [Range(1, Money.MaxAmountMinor)]
    public long AmountMinor { get; init; }

    [Required, StringLength(3, MinimumLength = 3)]
    public string Currency { get; init; } = "EGP";

    public DateOnly? ExpectedCloseDate { get; init; }
}

public sealed record ChangeDealStageRequest
{
    [Required]
    public DealStage Stage { get; init; }
}

public sealed record DealResponse(
    Guid Id,
    string Title,
    Guid ContactId,
    Guid OwnerUserId,
    long AmountMinor,
    string AmountFormatted,
    string Currency,
    DealStage Stage,
    bool IsOpen,
    DateOnly? ExpectedCloseDate,
    DateTimeOffset? ClosedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);
