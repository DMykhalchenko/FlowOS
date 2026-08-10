using FlowOS.Web.Payments;

namespace FlowOS.Tests.Component;

// #3736 — this convention is the ONLY link between a membership purchase and the money owed for it, so a
// consumer that starts from a payment (#3737's PaymentCompleted handler, #3738's cancellation) reaches the
// purchase through nothing else. The tests that matter are the negative ones: a consumer sees every
// payment, not only membership ones, and mis-parsing another subject's ref would activate a membership for
// a class booking.
public sealed class MembershipPurchaseOrderIdTests
{
    [Fact]
    public void RoundTrips_ThePurchaseId()
    {
        var purchaseId = Guid.NewGuid();

        Assert.True(MembershipPurchaseOrderId.TryParsePurchaseId(MembershipPurchaseOrderId.For(purchaseId), out var parsed));
        Assert.Equal(purchaseId, parsed);
    }

    // The control for every negative case below: the parser CAN answer "yes", so a "no" is a real refusal
    // and not a parser that rejects everything. Without this the five rejections could all pass on a
    // TryParse that was accidentally hardwired to false.
    [Theory]
    [InlineData("booking-")]
    [InlineData("membership-")]
    [InlineData("membership-purchase")]
    [InlineData("")]
    public void RefusesASubjectRefThisConventionDidNotProduce(string prefix)
    {
        Assert.False(MembershipPurchaseOrderId.TryParsePurchaseId(prefix + Guid.NewGuid(), out var parsed));
        Assert.Equal(Guid.Empty, parsed);
    }

    // A booking's ref and a purchase's ref must never be readable as each other, in either direction —
    // both parsers see every payment.
    [Fact]
    public void ABookingsSubjectRef_IsNotAPurchase_AndViceVersa()
    {
        var id = Guid.NewGuid();

        Assert.False(MembershipPurchaseOrderId.TryParsePurchaseId(BookingPaymentOrderId.For(id), out _));
        Assert.False(BookingPaymentOrderId.TryParseBookingId(MembershipPurchaseOrderId.For(id), out _));
    }

    [Fact]
    public void RefusesTheRightPrefixWithAGarbageId()
    {
        Assert.False(MembershipPurchaseOrderId.TryParsePurchaseId("membership-purchase-not-a-guid", out _));
    }
}
