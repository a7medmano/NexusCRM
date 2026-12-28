namespace NexusCRM.Domain;

public enum DealStage
{
    Lead = 1,
    Qualified = 2,
    Proposal = 3,
    Negotiation = 4,
    Won = 5,
    Lost = 6,
}

/// <summary>
/// Money in the pipeline. The amount is an integer in the minor unit, and the stage machine is
/// enforced here rather than in an endpoint: a won deal cannot quietly go back to "proposal"
/// and change last quarter's numbers.
/// </summary>
public sealed class Deal : AuditableEntity, ITenantScoped
{
    public const int TitleMaxLength = 160;

    private Deal()
    {
    }

    public Guid TenantId { get; set; }

    public string Title { get; private set; } = string.Empty;

    public Guid ContactId { get; private set; }

    public Guid OwnerUserId { get; private set; }

    /// <summary>Minor units of <see cref="Currency"/>. Never a floating point number.</summary>
    public long AmountMinor { get; private set; }

    public string Currency { get; private set; } = "EGP";

    public DealStage Stage { get; private set; } = DealStage.Lead;

    public DateOnly? ExpectedCloseDate { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    public bool IsOpen => Stage is not (DealStage.Won or DealStage.Lost);

    public static Deal Create(
        Guid tenantId,
        Guid contactId,
        Guid ownerUserId,
        string title,
        long amountMinor,
        string currency,
        DateOnly? expectedCloseDate = null)
    {
        if (tenantId == Guid.Empty)
        {
            throw new DomainValidationException(DomainErrorCodes.ValidationFailed, "A deal must belong to a tenant.");
        }

        if (contactId == Guid.Empty)
        {
            throw new DomainValidationException(DomainErrorCodes.ValidationFailed, "A deal must reference a contact.");
        }

        if (ownerUserId == Guid.Empty)
        {
            throw new DomainValidationException(DomainErrorCodes.ValidationFailed, "A deal must have an owner.");
        }

        Money.EnsureValid(amountMinor);
        var normalisedCurrency = Money.EnsureCurrency(currency);

        return new Deal
        {
            TenantId = tenantId,
            ContactId = contactId,
            OwnerUserId = ownerUserId,
            Title = NormaliseTitle(title),
            AmountMinor = amountMinor,
            Currency = normalisedCurrency,
            ExpectedCloseDate = expectedCloseDate,
            Stage = DealStage.Lead,
        };
    }

    public void UpdateDetails(string title, long amountMinor, string currency, DateOnly? expectedCloseDate)
    {
        if (!IsOpen)
        {
            throw new DomainConflictException(
                DomainErrorCodes.DealClosed,
                "A closed deal cannot be edited. Reopen it first.");
        }

        Money.EnsureValid(amountMinor);
        Title = NormaliseTitle(title);
        AmountMinor = amountMinor;
        Currency = Money.EnsureCurrency(currency);
        ExpectedCloseDate = expectedCloseDate;
    }

    /// <summary>
    /// The stage machine: any open stage moves to any other stage, and Won/Lost are terminal.
    /// Reopening is an explicit decision, not a side effect of an edit.
    /// </summary>
    public void MoveToStage(DealStage stage, DateTimeOffset now)
    {
        if (stage == Stage)
        {
            return;
        }

        if (!IsOpen)
        {
            throw new DomainConflictException(
                DomainErrorCodes.DealClosed,
                $"This deal is already {Stage}. Reopen it before moving it to {stage}.");
        }

        if (!Enum.IsDefined(stage))
        {
            throw new DomainValidationException(DomainErrorCodes.ValidationFailed, "Unknown deal stage.");
        }

        Stage = stage;
        ClosedAt = stage is DealStage.Won or DealStage.Lost ? now : null;
    }

    public void Reopen(DateTimeOffset now)
    {
        if (IsOpen)
        {
            return;
        }

        Stage = DealStage.Negotiation;
        ClosedAt = null;
        UpdatedAt = now;
    }

    private static string NormaliseTitle(string? title)
    {
        var trimmed = (title ?? string.Empty).Trim();
        if (trimmed.Length is 0 or > TitleMaxLength)
        {
            throw new DomainValidationException(
                DomainErrorCodes.ValidationFailed,
                $"The deal title must be between 1 and {TitleMaxLength} characters.");
        }

        return trimmed;
    }
}
