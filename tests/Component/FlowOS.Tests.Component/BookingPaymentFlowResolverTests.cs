using FlowOS.Modules.Payments.Application.Queries;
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

    // D52-X66b (#12216) — the owner's online-payment limit for the month is used up. A choice becomes pay on site, with its own reason, which is not
    // told on each class (the owner sees it in «Оплата»); a prepay-only class stays prepay, because its payer has no on-site way.
    [Fact]
    public void Describe_AtTheOnlineLimit_TurnsAChoiceIntoPayOnSite_WithItsOwnReason()
    {
        var result = BookingPaymentFlowResolver.Describe(PaymentTimingPolicy.Optional, priced: true, providerConnected: true, onlineLimitReached: true);

        Assert.Equal(BookingPayFlow.StudioOnly, result.Flow);
        Assert.Equal(BookingPayUnavailableReason.OnlineLimitReached, result.Reason);
        Assert.False(result.OwnerShouldBeTold);
    }

    [Fact]
    public void Describe_AtTheOnlineLimit_KeepsARequiredPrepayment()
        => Assert.Equal(
            BookingPayFlow.OnlineRequired,
            BookingPaymentFlowResolver.Describe(PaymentTimingPolicy.Required, priced: true, providerConnected: true, onlineLimitReached: true).Flow);

    [Fact]
    public void Describe_AtTheOnlineLimit_LeavesAFreeClassAndPolicyOffAsTheyWere()
    {
        Assert.Equal(BookingPayUnavailableReason.ClassNotPriced,
            BookingPaymentFlowResolver.Describe(PaymentTimingPolicy.Optional, priced: false, providerConnected: true, onlineLimitReached: true).Reason);
        Assert.Equal(BookingPayUnavailableReason.PolicyOff,
            BookingPaymentFlowResolver.Describe(PaymentTimingPolicy.Off, priced: true, providerConnected: true, onlineLimitReached: true).Reason);
    }

    // #2981 — StudioOnly was one answer to three different questions, so an owner could not tell "I chose
    // this" from "what I configured is not working". These pin the reason, and above all pin WHICH single
    // combination is worth telling the owner about.

    [Fact]
    public void Describe_NamesThePolicyAsTheReason_WhenTheOwnerTurnedOnlinePaymentOff()
    {
        var result = BookingPaymentFlowResolver.Describe(PaymentTimingPolicy.Off, priced: true, providerConnected: true);

        Assert.Equal(BookingPayFlow.StudioOnly, result.Flow);
        Assert.Equal(BookingPayUnavailableReason.PolicyOff, result.Reason);
        // A studio that wants no online payment must never be nagged about unpriced classes.
        Assert.False(result.OwnerShouldBeTold);
    }

    // #5571 — a SECOND blind spot #2981 did not close: a class that IS priced, whose owner has no rail
    // connected at all. Reproduced on staging as a practitioner-owned slot (DEC-094 rule 2, #4626) hosted
    // in a studio that DOES have a rail of its own — `BookingPage.razor` asks the OWNER's connections
    // (`Slot.Owner.ToSubject()`, #4544), so the studio's own rail is irrelevant here; what matters to this
    // resolver is only the boolean it was handed, which is why the case is exercised directly rather than
    // through any particular caller.
    [Theory]
    [InlineData(PaymentTimingPolicy.Optional)]
    [InlineData(PaymentTimingPolicy.Required)]
    public void Describe_NamesTheMissingProvider_AndSaysTheOwnerShouldBeTold_WhenTheClassIsPriced(PaymentTimingPolicy policy)
    {
        var result = BookingPaymentFlowResolver.Describe(policy, priced: true, providerConnected: false);

        Assert.Equal(BookingPayFlow.StudioOnly, result.Flow);
        Assert.Equal(BookingPayUnavailableReason.NoProvider, result.Reason);
        Assert.True(result.OwnerShouldBeTold);
    }

    // The free-class counterpart stays UNTOLD: nobody has set payments up at all, and a booking page
    // behaving as a plain booking for a free class is the honest, unremarkable result (unchanged by
    // #5571 — only the PRICED half of this reason gained a voice).
    [Fact]
    public void Describe_NamesTheMissingProvider_ButStaysSilent_WhenTheClassIsFree()
    {
        var result = BookingPaymentFlowResolver.Describe(PaymentTimingPolicy.Optional, priced: false, providerConnected: false);

        Assert.Equal(BookingPayUnavailableReason.NoProvider, result.Reason);
        Assert.False(result.OwnerShouldBeTold);
    }

    // The blind spot itself: everything the owner configured is correct, and the price is what stops the
    // charge. Observed on staging with the provider Connected, a policy set, and 1 of 552 slots priced.
    [Theory]
    [InlineData(PaymentTimingPolicy.Optional)]
    [InlineData(PaymentTimingPolicy.Required)]
    public void Describe_NamesThePrice_AndSaysTheOwnerShouldBeTold(PaymentTimingPolicy policy)
    {
        var result = BookingPaymentFlowResolver.Describe(policy, priced: false, providerConnected: true);

        Assert.Equal(BookingPayFlow.StudioOnly, result.Flow);
        Assert.Equal(BookingPayUnavailableReason.ClassNotPriced, result.Reason);
        Assert.True(result.OwnerShouldBeTold);
    }

    // Policy Off wins over an unpriced class: the owner's own decision is reported first, so turning
    // payments off is never followed by advice about prices they did not ask for.
    [Fact]
    public void Describe_PrefersTheOwnersOwnChoice_OverTheUnpricedClass()
    {
        var result = BookingPaymentFlowResolver.Describe(PaymentTimingPolicy.Off, priced: false, providerConnected: true);

        Assert.Equal(BookingPayUnavailableReason.PolicyOff, result.Reason);
        Assert.False(result.OwnerShouldBeTold);
    }

    [Theory]
    [InlineData(PaymentTimingPolicy.Optional, BookingPayFlow.Choice)]
    [InlineData(PaymentTimingPolicy.Required, BookingPayFlow.OnlineRequired)]
    public void Describe_ReportsNoReason_WhenOnlinePaymentIsActuallyOffered(
        PaymentTimingPolicy policy, BookingPayFlow expected)
    {
        var result = BookingPaymentFlowResolver.Describe(policy, priced: true, providerConnected: true);

        Assert.Equal(expected, result.Flow);
        Assert.Equal(BookingPayUnavailableReason.None, result.Reason);
        Assert.False(result.OwnerShouldBeTold);
    }

    // #5581 — "which connected rail can charge" used to be a copy of this same lambda at each of
    // BookingPage.razor, EventDetailClient and CreateSlotPage.razor, and one of the three (CreateSlotPage)
    // silently fell behind at LiqPay-only when Monobank was wired in at #5014. This pins the shared
    // predicate all three now call, so a Monobank-only, Connected connection classifies the same way
    // everywhere — the regression this issue asked for, seen failing against the old CreateSlotPage check.
    [Fact]
    public void AnyConnectedRailCanCharge_IsTrue_ForAMonobankOnlyConnectedRail()
    {
        var connections = new[] { Connection(PaymentProvider.Monobank, "Connected") };

        Assert.True(BookingPaymentFlowResolver.AnyConnectedRailCanCharge(connections));
    }

    [Fact]
    public void AnyConnectedRailCanCharge_IsTrue_ForALiqPayOnlyConnectedRail()
    {
        var connections = new[] { Connection(PaymentProvider.LiqPay, "Connected") };

        Assert.True(BookingPaymentFlowResolver.AnyConnectedRailCanCharge(connections));
    }

    // #6668 — a seeded DEMO tenant's LiqPay credential is a declared placeholder (#3881): the connection is
    // Connected but can never charge, so counting it offered «pay now» and let the checkout refuse it. The
    // control is the sibling case below — a real LiqPay connection, same status, must still count — so this
    // is the flag deciding, not a provider or status that happens to differ.
    [Fact]
    public void AnyConnectedRailCanCharge_IsFalse_ForADemoPlaceholderCredential_ButTrueForARealOne()
    {
        var demo = Connection(PaymentProvider.LiqPay, "Connected") with { IsDemoPlaceholder = true };
        var real = Connection(PaymentProvider.LiqPay, "Connected");

        Assert.False(BookingPaymentFlowResolver.AnyConnectedRailCanCharge([demo]));
        Assert.True(BookingPaymentFlowResolver.AnyConnectedRailCanCharge([real]));
        Assert.Equal(BookingPayFlow.StudioOnly, BookingPaymentFlowResolver.Resolve(
            PaymentTimingPolicy.Optional, priced: true,
            providerConnected: BookingPaymentFlowResolver.AnyConnectedRailCanCharge([demo])));
    }

    [Fact]
    public void AnyConnectedRailCanCharge_IsFalse_WhenNoConnectionIsConnected()
    {
        var connections = new[] { Connection(PaymentProvider.Monobank, "Disconnected") };

        Assert.False(BookingPaymentFlowResolver.AnyConnectedRailCanCharge(connections));
    }

    [Fact]
    public void AnyConnectedRailCanCharge_IsFalse_ForNoConnections()
        => Assert.False(BookingPaymentFlowResolver.AnyConnectedRailCanCharge([]));

    private static PaymentProviderConnectionDto Connection(PaymentProvider provider, string status) => new(
        Guid.NewGuid(), provider.ToString(), status, CredentialVersion: 1,
        PayoutMaskedAccountDisplay: null, PayoutRecipientDisplayName: null,
        ConnectedByUserId: Guid.NewGuid(), ConnectedAt: DateTimeOffset.UtcNow, UpdatedAt: DateTimeOffset.UtcNow,
        DisconnectedAt: null, LastVerifiedAt: null);
}
