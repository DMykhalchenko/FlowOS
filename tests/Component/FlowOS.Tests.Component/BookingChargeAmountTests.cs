using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Component;

// #5880 — a discounted-trial claim owes the trial price (30000) on its order, but the pay path charged the
// slot's list price (50000): four completed prod payments took 500 UAH against a 300 UAH obligation and the
// order ended over-settled, which is what raised the overpayment / double-payment notifications.
public sealed class BookingChargeAmountTests
{
    private const long ListPrice = 50_000;
    private const long TrialPrice = 30_000;

    private static PaymentStatusView OrderOwing(long outstanding) =>
        new(Status: null, AmountKopecks: outstanding, FailureCode: null, OutstandingKopecks: outstanding, AttemptUnderThisRefStatus: null);

    private static PaymentStatusView NoOrderYet() =>
        new(Status: null, AmountKopecks: 0, FailureCode: null, OutstandingKopecks: null, AttemptUnderThisRefStatus: null);

    [Fact]
    public void ChargeKopecks_DiscountedTrialOrder_ChargesWhatTheOrderOwes_NotTheListPrice()
    {
        Assert.Equal(TrialPrice, EventDetailClient.ChargeKopecks(OrderOwing(TrialPrice), isDiscountedTrial: true, ListPrice));
    }

    [Fact]
    public void ChargeKopecks_FullPriceOrder_ChargesTheOrderAmount()
    {
        Assert.Equal(ListPrice, EventDetailClient.ChargeKopecks(OrderOwing(ListPrice), isDiscountedTrial: false, ListPrice));
    }

    [Fact]
    public void ChargeKopecks_PartlySettledOrder_ChargesTheRemainderOnly()
    {
        Assert.Equal(20_000, EventDetailClient.ChargeKopecks(OrderOwing(20_000), isDiscountedTrial: false, ListPrice));
    }

    [Fact]
    public void ChargeKopecks_NoOrderYet_FullPriceClass_FallsBackToTheListPrice()
    {
        Assert.Equal(ListPrice, EventDetailClient.ChargeKopecks(NoOrderYet(), isDiscountedTrial: false, ListPrice));
    }

    [Fact]
    public void ChargeKopecks_NoOrderYet_DiscountedTrial_RefusesRatherThanChargeTheListPrice()
    {
        Assert.Null(EventDetailClient.ChargeKopecks(NoOrderYet(), isDiscountedTrial: true, ListPrice));
    }

    [Fact]
    public void OwedKopecks_DiscountedTrialOrder_IsWhatThePayerIsShown()
    {
        Assert.Equal(TrialPrice, EventDetailClient.OwedKopecks(OrderOwing(TrialPrice), ListPrice));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-20_000)]
    public void OwedKopecks_SettledOrOverSettledOrder_OwesNothing_NotTheListPrice(long outstanding)
    {
        Assert.Equal(0, EventDetailClient.OwedKopecks(OrderOwing(outstanding), ListPrice));
    }
}
