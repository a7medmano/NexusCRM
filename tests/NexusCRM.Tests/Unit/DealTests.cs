using NexusCRM.Domain;
using Xunit;

namespace NexusCRM.Tests.Unit;

[Trait("Category", "Unit")]
public sealed class DealTests
{
    private static readonly Guid TenantId = Guid.CreateVersion7();
    private static readonly Guid ContactId = Guid.CreateVersion7();
    private static readonly Guid OwnerId = Guid.CreateVersion7();
    private static readonly DateTimeOffset Now = new(2027, 1, 12, 9, 0, 0, TimeSpan.Zero);

    private static Deal NewDeal(long amountMinor = 125_000) =>
        Deal.Create(TenantId, ContactId, OwnerId, "Warehouse fleet pilot", amountMinor, "EGP");

    [Fact]
    public void A_new_deal_starts_in_lead_and_is_open()
    {
        var deal = NewDeal();

        Assert.Equal(DealStage.Lead, deal.Stage);
        Assert.True(deal.IsOpen);
        Assert.Null(deal.ClosedAt);
        Assert.Equal(TenantId, deal.TenantId);
    }

    [Fact]
    public void Amounts_are_minor_units_and_never_floating_point()
    {
        var deal = NewDeal(125_000);

        Assert.Equal(125_000L, deal.AmountMinor);
        Assert.Equal("1,250.00 EGP", Money.Format(deal.AmountMinor, deal.Currency));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(Money.MaxAmountMinor + 1)]
    public void An_impossible_amount_is_refused(long amountMinor)
    {
        var error = Assert.Throws<DomainValidationException>(() => NewDeal(amountMinor));
        Assert.Equal(DomainErrorCodes.InvalidAmount, error.Code);
    }

    [Fact]
    public void An_unsupported_currency_is_refused()
    {
        var error = Assert.Throws<DomainValidationException>(
            () => Deal.Create(TenantId, ContactId, OwnerId, "Deal", 1000, "XYZ"));

        Assert.Equal(DomainErrorCodes.UnsupportedCurrency, error.Code);
    }

    [Fact]
    public void Currency_is_normalised_to_upper_case()
    {
        var deal = Deal.Create(TenantId, ContactId, OwnerId, "Deal", 1000, " usd ");
        Assert.Equal("USD", deal.Currency);
    }

    [Fact]
    public void Winning_a_deal_stamps_the_close_time()
    {
        var deal = NewDeal();

        deal.MoveToStage(DealStage.Won, Now);

        Assert.Equal(DealStage.Won, deal.Stage);
        Assert.False(deal.IsOpen);
        Assert.Equal(Now, deal.ClosedAt);
    }

    [Fact]
    public void A_closed_deal_cannot_be_moved_again()
    {
        var deal = NewDeal();
        deal.MoveToStage(DealStage.Won, Now);

        var error = Assert.Throws<DomainConflictException>(() => deal.MoveToStage(DealStage.Proposal, Now));

        Assert.Equal(DomainErrorCodes.DealClosed, error.Code);
    }

    [Fact]
    public void A_closed_deal_cannot_be_edited()
    {
        var deal = NewDeal();
        deal.MoveToStage(DealStage.Lost, Now);

        var error = Assert.Throws<DomainConflictException>(
            () => deal.UpdateDetails("New title", 5_000, "EGP", null));

        Assert.Equal(DomainErrorCodes.DealClosed, error.Code);
    }

    [Fact]
    public void Reopening_puts_the_deal_back_in_negotiation_and_clears_the_close_time()
    {
        var deal = NewDeal();
        deal.MoveToStage(DealStage.Won, Now);

        deal.Reopen(Now.AddDays(1));

        Assert.Equal(DealStage.Negotiation, deal.Stage);
        Assert.Null(deal.ClosedAt);
        Assert.True(deal.IsOpen);
    }

    [Fact]
    public void Moving_to_the_same_stage_is_a_no_op()
    {
        var deal = NewDeal();
        var closedAtBefore = deal.ClosedAt;

        deal.MoveToStage(DealStage.Lead, Now);

        Assert.Equal(DealStage.Lead, deal.Stage);
        Assert.Equal(closedAtBefore, deal.ClosedAt);
    }

    [Fact]
    public void A_deal_needs_a_contact_and_an_owner()
    {
        Assert.Throws<DomainValidationException>(
            () => Deal.Create(TenantId, Guid.Empty, OwnerId, "Deal", 1000, "EGP"));

        Assert.Throws<DomainValidationException>(
            () => Deal.Create(TenantId, ContactId, Guid.Empty, "Deal", 1000, "EGP"));
    }
}
