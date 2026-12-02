using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Web.Booking;

namespace FlowOS.Tests.Component;

// #7558, DEC-304 item 3 — a signed-in person is asked again when an edition newer than the newest they agreed to is in force; signing up counts as agreeing.
public sealed class PlatformConsentStandingTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);

    private static ConsentRecord Agreed(int terms, int policy) => new(terms, policy, At, ConsentChannel.PublicPage);

    [Fact]
    public void SignedUpUnderTheEditionsInForce_AndNeverBooked_IsNotAsked() =>
        Assert.False(PlatformConsentStanding.AsksAgain(termsInForce: 1, policyInForce: 1, termsAtSignUp: 1, policyAtSignUp: 1, []));

    [Fact]
    public void ANewerTermsEditionSinceSignUp_IsAsked() =>
        Assert.True(PlatformConsentStanding.AsksAgain(termsInForce: 2, policyInForce: 1, termsAtSignUp: 1, policyAtSignUp: 1, []));

    [Fact]
    public void ANewerPolicyEditionAlone_IsAsked() =>
        Assert.True(PlatformConsentStanding.AsksAgain(termsInForce: 1, policyInForce: 2, termsAtSignUp: 1, policyAtSignUp: 1, []));

    [Fact]
    public void ABookingThatRecordedTheEditionsInForce_SettlesIt() =>
        Assert.False(PlatformConsentStanding.AsksAgain(2, 2, 1, 1, [Agreed(1, 1), Agreed(2, 2)]));

    [Fact]
    public void AnOlderBookingRecord_DoesNotSettleANewerEdition() =>
        Assert.True(PlatformConsentStanding.AsksAgain(3, 2, 1, 1, [Agreed(2, 2)]));

    [Fact]
    public void EachDocumentIsJudgedOnItsOwn_TheNewestOfEachAct() =>
        Assert.False(PlatformConsentStanding.AsksAgain(2, 2, termsAtSignUp: 2, policyAtSignUp: 1, [Agreed(1, 2)]));
}
