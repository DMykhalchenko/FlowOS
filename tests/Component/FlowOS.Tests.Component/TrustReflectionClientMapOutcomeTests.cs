using FlowOS.Web.Student;

namespace FlowOS.Tests.Component;

// #3165 — the domain-code → ConfirmPresenceOutcome mapping is TOTAL: a code the aggregate does not raise
// today (a guard added to SelfAttestAfterSeal/JoinBySelfAttest later) must map to a handled Failed, never
// leak uncaught. Extracted from ConfirmPresenceAsync's catch so exactly that case is testable here.
public sealed class TrustReflectionClientMapOutcomeTests
{
    [Theory]
    [InlineData("act.already_present", ConfirmPresenceOutcome.Confirmed)]
    [InlineData("act.part_already_exists", ConfirmPresenceOutcome.Confirmed)]
    [InlineData("act.not_uncorroborated_host_marked_walkin", ConfirmPresenceOutcome.Confirmed)]
    [InlineData("act.non_fulfilment_not_self_correctable", ConfirmPresenceOutcome.NotSelfCorrectable)]
    [InlineData("act.reflection_window_closed", ConfirmPresenceOutcome.Unavailable)]
    [InlineData("act.occurrence_not_sealed", ConfirmPresenceOutcome.Unavailable)]
    [InlineData("act.occurrence_not_found", ConfirmPresenceOutcome.Unavailable)]
    [InlineData("act.no_expected_part_for_subject", ConfirmPresenceOutcome.Unavailable)]
    public void MapsEveryKnownCode(string code, ConfirmPresenceOutcome expected)
        => Assert.Equal(expected, TrustReflectionClient.MapConfirmOutcome(code));

    [Fact]
    public void AnUnknownDomainCode_MapsToFailed_NotAnEscape()
    {
        // A guard code that does not exist today — the whole point of the rest-arm (#3165). Before the
        // extraction, ConfirmPresenceAsync's per-code catches would have let this propagate uncaught.
        Assert.Equal(ConfirmPresenceOutcome.Failed, TrustReflectionClient.MapConfirmOutcome("act.some_future_guard"));
    }
}
