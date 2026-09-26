using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Web.Payments;

namespace FlowOS.Tests.Component;

// DEC-148 rule 2 (#6362) — the only link between a settlement and the walk-in part it stamps. Every settlement
// consumer sees every payment, so the negative cases are the ones that matter: mis-reading a booking's ref as a
// walk-in would stamp a part nobody paid for.
public sealed class WalkInPaymentOrderIdTests
{
    [Fact]
    public void RoundTrips_TheSlotAndThePerson()
    {
        var slotId = Guid.NewGuid();
        var actor = PlatformActorId.New();

        Assert.True(WalkInPaymentOrderId.TryParse(WalkInPaymentOrderId.For(slotId, actor), out var parsedSlot, out var parsedActor));
        Assert.Equal(slotId, parsedSlot);
        Assert.Equal(actor, parsedActor);
    }

    // A retried attempt carries ":retry:<hex>" on its provider ref — a successful retry read as "not mine" would
    // leave a paid walk-in asleep (#3737's defect, for this convention).
    [Fact]
    public void RoundTrips_ThroughARetryReference()
    {
        var slotId = Guid.NewGuid();
        var actor = PlatformActorId.New();
        var retry = LiqPayAttemptReference.NewRetryRef(WalkInPaymentOrderId.For(slotId, actor));

        Assert.True(WalkInPaymentOrderId.TryParse(retry, out var parsedSlot, out var parsedActor));
        Assert.Equal(slotId, parsedSlot);
        Assert.Equal(actor, parsedActor);
    }

    // Fits the payment row's provider_order_ref column (128) even as a retry.
    [Fact]
    public void ARetryReference_FitsTheProviderOrderRefColumn()
        => Assert.True(LiqPayAttemptReference.NewRetryRef(WalkInPaymentOrderId.For(Guid.NewGuid(), PlatformActorId.New())).Length <= 128);

    [Fact]
    public void OtherSubjectsRefs_AreNotAWalkIn()
    {
        var id = Guid.NewGuid();

        Assert.False(WalkInPaymentOrderId.TryParse(BookingPaymentOrderId.For(id), out _, out _));
        Assert.False(WalkInPaymentOrderId.TryParse(MembershipPurchaseOrderId.For(id), out _, out _));
        Assert.False(BookingPaymentOrderId.TryParseBookingId(WalkInPaymentOrderId.For(id, PlatformActorId.New()), out _));
    }

    [Theory]
    [InlineData("walk-in-")]
    [InlineData("walk-in-not-a-guid-at-all")]
    [InlineData("walk-in-0123456789abcdef0123456789abcdef")]
    [InlineData("walk-in-0123456789abcdef0123456789abcdef_0123456789abcdef0123456789abcdef")]
    [InlineData("")]
    public void RefusesMalformedRefs(string orderId)
        => Assert.False(WalkInPaymentOrderId.TryParse(orderId, out _, out _));
}
