using FlowOS.Web.Account;

namespace FlowOS.Tests.Component;

// #11954 — the marker every new-account door appends to its first screen; gtm-loader.js turns it into signup_complete.
public sealed class SignupCompleteEventTests
{
    [Theory]
    [InlineData("/me/feed", null, "/me/feed?fos_evt=signup_complete")]
    [InlineData("/onboarding/host", "host", "/onboarding/host?fos_evt=signup_complete&fos_ep_intent=host")]
    [InlineData("/settings?active=profile&gate=new-account", null, "/settings?active=profile&gate=new-account&fos_evt=signup_complete")]
    [InlineData("/settings?active=profile&gate=new-account", "teach",
        "/settings?active=profile&gate=new-account&fos_evt=signup_complete&fos_ep_intent=teach")]
    [InlineData("/events/3f2b8c1e-0000-4000-8000-000000011954/book?booked=7", null,
        "/events/3f2b8c1e-0000-4000-8000-000000011954/book?booked=7&fos_evt=signup_complete")]
    [InlineData("/me/feed#today", "learn", "/me/feed?fos_evt=signup_complete&fos_ep_intent=learn#today")]
    public void AppendTo_AddsTheMarker_BeforeAnyFragment(string url, string? intent, string expected)
    {
        Assert.Equal(expected, SignupCompleteEvent.AppendTo(url, Parse(intent)));
    }

    // DEC-331 — these load no tag, so the marker could never fire there and would only stand in a shareable address.
    [Theory]
    [InlineData("/s/lotus/book/3f2b8c1e-0000-4000-8000-000000011954?booked=7")]
    [InlineData("/p/olha-koval")]
    [InlineData("/gift/abc")]
    public void AppendTo_LeavesAnUntaggedRouteAlone(string url)
    {
        Assert.Equal(url, SignupCompleteEvent.AppendTo(url, Parse("host")));
    }

    private static RegistrationIntent? Parse(string? value) =>
        RegistrationIntentCookie.TryParse(value, out var intent) ? intent : null;
}
