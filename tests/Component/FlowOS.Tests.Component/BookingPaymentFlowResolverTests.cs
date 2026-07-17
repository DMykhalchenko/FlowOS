using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;
using Xunit;

namespace FlowOS.Tests.Component;

// #2950 — the booking page's payment-timing decision. The money-critical branch: online prepay is only
// ever offered/forced when the class is priced AND an online provider is connected; every other case
// (Off, free class, no provider) is pay-at-studio, so Confirm never routes a free or unchargeable class
// into a checkout.
public sealed class BookingPaymentFlowResolverTests
{
    [Theory]
    // Off is always pay-at-studio, whatever the class or provider.
    [InlineData(PaymentTimingPolicy.Off, true, true, BookingPayFlow.StudioOnly)]
    [InlineData(PaymentTimingPolicy.Off, false, false, BookingPayFlow.StudioOnly)]
    // Optional offers the choice only when it can actually charge (priced + provider); else pay-at-studio.
    [InlineData(PaymentTimingPolicy.Optional, true, true, BookingPayFlow.Choice)]
    [InlineData(PaymentTimingPolicy.Optional, false, true, BookingPayFlow.StudioOnly)]  // free class
    [InlineData(PaymentTimingPolicy.Optional, true, false, BookingPayFlow.StudioOnly)]  // no provider
    // Required forces online prepay only when it can charge; a free or unconnected class can't, so studio.
    [InlineData(PaymentTimingPolicy.Required, true, true, BookingPayFlow.OnlineRequired)]
    [InlineData(PaymentTimingPolicy.Required, false, true, BookingPayFlow.StudioOnly)]  // free can't be prepaid
    [InlineData(PaymentTimingPolicy.Required, true, false, BookingPayFlow.StudioOnly)]  // no provider to charge
    public void Resolve_MapsPolicyAndAvailabilityToFlow(
        PaymentTimingPolicy policy, bool priced, bool providerConnected, BookingPayFlow expected)
        => Assert.Equal(expected, BookingPaymentFlowResolver.Resolve(policy, priced, providerConnected));
}
