using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Component;

// #3443 — what is left in the Web layer once the money rule moved to PaymentStatusView.CanOpenCheckout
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
    public void NeedsPayment_IsTheFlowAndTheBalanceTogether(BookingPayFlow flow, bool canOpenCheckout, bool expected)
        => Assert.Equal(expected, new BookingPaymentState(flow, 25000, canOpenCheckout).NeedsPayment);
}
