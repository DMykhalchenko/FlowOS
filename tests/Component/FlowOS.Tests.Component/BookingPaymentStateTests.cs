using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Component;

// #3443 — what is left in the Web layer once the money rule moved to PaymentStatusView.CanPay
// (covered by PaymentStatusViewTests): only the studio's own flow. The pair below is the whole contract —
// the flow can veto a chargeable order, and it cannot conjure a charge for one that owes nothing.
public sealed class BookingPaymentStateTests
{
    [Theory]
    [InlineData(BookingPayFlow.OnlineRequired, true, true)]
    [InlineData(BookingPayFlow.Choice, true, true)]
    // Policy off, no provider connected, or a free class — the money question is settled at the desk,
    // whatever the balance says.
    [InlineData(BookingPayFlow.StudioOnly, true, false)]
    [InlineData(BookingPayFlow.OnlineRequired, false, false)]
    public void NeedsPayment_IsTheFlowAndTheBalanceTogether(BookingPayFlow flow, bool canPay, bool expected)
        => Assert.Equal(expected, new BookingPaymentState(flow, 25000, canPay, HasOutstandingDebt: true).NeedsPayment);

    // #3637 — the two are NOT interchangeable, and using the wrong one is a double charge.
    //
    // `CanPay` reads a missing order as "may be owed", which is right when a payer pressed a key and wrong
    // when nothing asked them: a booking drawn from a MEMBERSHIP provisions no order at all
    // (OrderOnBookingConfirmedHandler returns early on MembershipId), so it arrives here as CanPay=true with
    // no debt. A load path acting on NeedsPayment would send that student to LiqPay to pay a second time for
    // a class their membership already covered.
    [Fact]
    public void MembershipBooking_LooksPayableButOwesNothing_SoOnlyOwesPaymentRefusesIt()
    {
        var membershipDrawn = new BookingPaymentState(
            BookingPayFlow.OnlineRequired, 25000, CanPay: true, HasOutstandingDebt: false);

        Assert.True(membershipDrawn.NeedsPayment);
        Assert.False(membershipDrawn.OwesPayment);
    }

    [Fact]
    public void ARealDebt_SatisfiesBothForms()
    {
        var owed = new BookingPaymentState(
            BookingPayFlow.OnlineRequired, 25000, CanPay: true, HasOutstandingDebt: true);

        Assert.True(owed.NeedsPayment);
        Assert.True(owed.OwesPayment);
    }

    [Fact]
    public void StudioOnlyFlow_RefusesOwesPaymentEvenWithARealDebt()
    {
        // The debt is real and collectable — at the desk. Nothing online should divert the page for it.
        var owedAtTheDesk = new BookingPaymentState(
            BookingPayFlow.StudioOnly, 25000, CanPay: true, HasOutstandingDebt: true);

        Assert.False(owedAtTheDesk.OwesPayment);
    }
}
