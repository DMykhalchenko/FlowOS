using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

// #3180d — the order_id correlation carried across the async billing boundary. A round-trip must survive
// the string that LiqPay echoes back, and a malformed/foreign order_id must be rejected (not
// misinterpreted) so an unrelated callback can never resolve to a subject.
public sealed class BillingOrderReferenceTests
{
    private static readonly SubscriptionSubject Studio = SubscriptionSubject.Studio(new TenantId(Guid.NewGuid()));
    private static readonly SubscriptionSubject Practitioner = SubscriptionSubject.Practitioner(new PlatformActorId(Guid.NewGuid()));

    [Theory]
    [InlineData(BillingChargePurpose.Capture)]
    [InlineData(BillingChargePurpose.Renewal)]
    public void RoundTrips_ThroughOrderId_ForAStudio(BillingChargePurpose purpose)
    {
        var reference = BillingOrderReference.New(purpose, Studio, BillingPeriod.Month);

        Assert.True(BillingOrderReference.TryParse(reference.ToOrderId(), out var parsed));
        Assert.Equal(reference, parsed);
        Assert.Equal(purpose, parsed.Purpose);
        Assert.Equal(Studio, parsed.Subject);
    }

    [Fact]
    public void RoundTrips_ForAPractitioner()
    {
        var reference = BillingOrderReference.New(BillingChargePurpose.Renewal, Practitioner, BillingPeriod.Month);

        Assert.True(BillingOrderReference.TryParse(reference.ToOrderId(), out var parsed));
        Assert.Equal(Practitioner, parsed.Subject);
    }

    [Fact]
    public void New_ProducesADistinctNonce_PerCharge()
    {
        var a = BillingOrderReference.New(BillingChargePurpose.Renewal, Studio, BillingPeriod.Month);
        var b = BillingOrderReference.New(BillingChargePurpose.Renewal, Studio, BillingPeriod.Month);

        // Same purpose + subject, different order_id — so two charges never share a dedup key.
        Assert.NotEqual(a.ToOrderId(), b.ToOrderId());
    }

    // #12368 — the priced period survives the round trip; an order issued before it was carried still parses, without one.
    [Theory]
    [InlineData(BillingPeriod.Month)]
    [InlineData(BillingPeriod.SixMonth)]
    [InlineData(BillingPeriod.Year)]
    public void RoundTrips_ThePricedPeriod(BillingPeriod period)
    {
        Assert.True(BillingOrderReference.TryParse(
            BillingOrderReference.New(BillingChargePurpose.Capture, Studio, period).ToOrderId(), out var parsed));
        Assert.Equal(period, parsed.Period);
    }

    [Fact]
    public void ParsesAnOrderIssuedWithoutAPeriod()
    {
        Assert.True(BillingOrderReference.TryParse("plat:capture:studio:00000000000000000000000000000000:n", out var parsed));
        Assert.Null(parsed.Period);
        Assert.Equal("plat:capture:studio:00000000000000000000000000000000:n", parsed.ToOrderId());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-an-order")]
    [InlineData("pay:capture:studio:abc")]                       // wrong prefix, too few parts
    [InlineData("plat:capture:studio:not-a-guid:nonce")]         // subject id not a guid
    [InlineData("plat:teleport:studio:00000000000000000000000000000000:n")] // unknown purpose
    [InlineData("plat:capture:galaxy:00000000000000000000000000000000:n")]  // unknown subject kind
    [InlineData("plat:capture:studio:00000000000000000000000000000000:")]   // empty nonce
    [InlineData("plat:capture:studio:00000000000000000000000000000000:n:century")] // unknown period
    [InlineData("plat:capture:studio:00000000000000000000000000000000:n:7")]       // a number that is no period
    public void Rejects_MalformedOrForeignOrderIds(string? orderId)
    {
        Assert.False(BillingOrderReference.TryParse(orderId, out _));
    }

    // A Payments-module order_id ("sub:studio:abc" shape) must never resolve here — the two billing contexts
    // are separate, and the "plat" prefix is what keeps a foreign callback from finding a subject.
    [Fact]
    public void Rejects_APaymentsModuleStyleOrderId()
    {
        Assert.False(BillingOrderReference.TryParse("sub:studio:abc", out _));
    }
}
