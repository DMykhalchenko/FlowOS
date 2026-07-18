using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;

namespace FlowOS.Tests.Component;

// #2981 — WHEN the owner is told that a free class will not offer online prepay. The notice text is the
// easy part; this is the part that decides whom we interrupt.
//
// The bug it closes: an owner connects a provider, sets a policy, opens their own booking page, and finds
// no payment step. Both things they configured are correct; a third they may not associate with payment
// at all — the class price — silently overrode them. On staging the provider was Connected, the policy
// was set, and 1 slot out of 552 carried a price. The owner's reasonable reading is "the integration is
// broken".
//
// The other half matters just as much: a studio that never wanted online payment, or never connected a
// provider, must be told NOTHING. A note that fires for them is nagging about a state they chose, and a
// surface that nags is one people stop reading — which would cost the one case that matters.
public sealed class FreeClassPrepayNoticeTests
{
    [Theory]
    [InlineData(PaymentTimingPolicy.Optional)]
    [InlineData(PaymentTimingPolicy.Required)]
    public void EverythingConfigured_ButTheClassIsFree_IsTheOneCaseWorthTelling(PaymentTimingPolicy policy)
    {
        var result = BookingPaymentFlowResolver.Describe(policy, priced: false, providerConnected: true);

        Assert.True(result.OwnerShouldBeTold);
        Assert.Equal(BookingPayUnavailableReason.ClassNotPriced, result.Reason);
    }

    [Fact]
    public void APricedClass_HasNothingToExplain()
    {
        var result = BookingPaymentFlowResolver.Describe(
            PaymentTimingPolicy.Optional, priced: true, providerConnected: true);

        Assert.False(result.OwnerShouldBeTold);
    }

    // The owner deliberately chose no online payment. Saying anything here is nagging about their own
    // decision — and the policy check deliberately comes FIRST, so their choice outranks the price.
    [Fact]
    public void PolicyOff_SaysNothing_EvenWhenTheClassIsFree()
    {
        var result = BookingPaymentFlowResolver.Describe(
            PaymentTimingPolicy.Off, priced: false, providerConnected: true);

        Assert.False(result.OwnerShouldBeTold);
        Assert.Equal(BookingPayUnavailableReason.PolicyOff, result.Reason);
    }

    // No provider connected: the booking page behaving as a plain booking is the honest result, and the
    // owner has not asked for anything else yet. Telling them about prices here would answer a question
    // they never asked.
    [Fact]
    public void NoProviderConnected_SaysNothing_EvenWhenTheClassIsFree()
    {
        var result = BookingPaymentFlowResolver.Describe(
            PaymentTimingPolicy.Optional, priced: false, providerConnected: false);

        Assert.False(result.OwnerShouldBeTold);
        Assert.Equal(BookingPayUnavailableReason.NoProvider, result.Reason);
    }

    // The notice reads the same predicate the booking page reads, so the sentence on the editor and the
    // behaviour on the booking page cannot disagree. If they were derived separately, they would.
    [Fact]
    public void TheNoticeAndTheBookingPage_AgreeByConstruction()
    {
        var described = BookingPaymentFlowResolver.Describe(
            PaymentTimingPolicy.Required, priced: false, providerConnected: true);
        var flow = BookingPaymentFlowResolver.Resolve(
            PaymentTimingPolicy.Required, priced: false, providerConnected: true);

        Assert.Equal(flow, described.Flow);
        Assert.Equal(BookingPayFlow.StudioOnly, flow);
        Assert.True(described.OwnerShouldBeTold);
    }
}
