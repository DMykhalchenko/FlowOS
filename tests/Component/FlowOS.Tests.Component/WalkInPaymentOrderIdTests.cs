using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Web.Payments;

namespace FlowOS.Tests.Component;

// DEC-148 rule 2 (#6362) — the only link between a settlement and the walk-in part it stamps. Every settlement
// consumer sees every payment, so the negative cases are the ones that matter: mis-reading a booking's ref as a
// walk-in would stamp a part nobody paid for.
public sealed class WalkInPaymentOrderIdTests
{
    [Fact]
    public void RoundTrips_ThePartId()
    {
        var partId = Guid.NewGuid();

        Assert.True(WalkInPaymentOrderId.TryParsePartId(WalkInPaymentOrderId.For(partId), out var parsed));
        Assert.Equal(partId, parsed);
    }

    // A retried attempt carries ":retry:<hex>" on its provider ref — a successful retry read as "not mine" would
    // leave a paid walk-in asleep (#3737's defect, for this convention).
    [Fact]
    public void RoundTrips_ThroughARetryReference()
    {
        var partId = Guid.NewGuid();

        Assert.True(WalkInPaymentOrderId.TryParsePartId(LiqPayAttemptReference.NewRetryRef(WalkInPaymentOrderId.For(partId)), out var parsed));
        Assert.Equal(partId, parsed);
    }

    // DEC-150 (#6396) — cash taken for the rest carries ":desk:<n>"; read as "not mine", a walk-in's or a booking's
    // consumer would lose the settlement that paid it.
    [Fact]
    public void RoundTrips_ThroughADeskReference()
    {
        var id = Guid.NewGuid();

        Assert.True(WalkInPaymentOrderId.TryParsePartId(LiqPayAttemptReference.DeskRef(WalkInPaymentOrderId.For(id), 0), out var part));
        Assert.True(BookingPaymentOrderId.TryParseBookingId(LiqPayAttemptReference.DeskRef(BookingPaymentOrderId.For(id), 2), out var booking));
        Assert.Equal((id, id), (part, booking));
    }

    // monobank receives the ref verbatim and documents no limit; the longest it has accepted from us is a booking
    // retry (83, measured on staging 2026-09-27). A walk-in retry must not be longer than that proven shape.
    [Fact]
    public void ARetryReference_IsNoLongerThanABookingRetry()
    {
        var id = Guid.NewGuid();

        Assert.True(
            LiqPayAttemptReference.NewRetryRef(WalkInPaymentOrderId.For(id)).Length
            <= LiqPayAttemptReference.NewRetryRef(BookingPaymentOrderId.For(id)).Length);
    }

    [Fact]
    public void OtherSubjectsRefs_AreNotAWalkIn_AndViceVersa()
    {
        var id = Guid.NewGuid();

        Assert.False(WalkInPaymentOrderId.TryParsePartId(BookingPaymentOrderId.For(id), out _));
        Assert.False(WalkInPaymentOrderId.TryParsePartId(MembershipPurchaseOrderId.For(id), out _));
        Assert.False(BookingPaymentOrderId.TryParseBookingId(WalkInPaymentOrderId.For(id), out _));
        Assert.False(MembershipPurchaseOrderId.TryParsePurchaseId(WalkInPaymentOrderId.For(id), out _));
    }

    [Theory]
    [InlineData("walk-in-")]
    [InlineData("walk-in-not-a-guid")]
    [InlineData("walk-in")]
    [InlineData("")]
    public void RefusesMalformedRefs(string orderId)
        => Assert.False(WalkInPaymentOrderId.TryParsePartId(orderId, out _));
}
