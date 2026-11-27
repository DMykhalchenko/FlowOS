// SPDX-License-Identifier: Apache-2.0
using System.Diagnostics;
using FlowOS.Web.Analytics;
using FlowOS.Web.Observability;
using Xunit;

namespace FlowOS.Tests.Component;

// #11605, #11582 — the guest's personal link /b/{Token} cancels the booking, so whoever reads it out of a log, a trace or an analytics tag holds the booking.
public sealed class BookingLinkSecrecyTests
{
    private const string Token = "guest-link-guest-link-guest-link-guest-link";

    [Theory]
    [InlineData("/b/" + Token, "/b/***")]
    [InlineData("/B/" + Token + "?a=1", "/B/***?a=1")]
    [InlineData("/b/return/" + Token, "/b/return/***")]
    [InlineData("/account/sign-in?returnUrl=%2Fb%2F" + Token, "/account/sign-in?returnUrl=%2Fb%2F***")]
    [InlineData("/error?from=%252fb%252f" + Token + "&a=1", "/error?from=%252fb%252f***&a=1")]
    [InlineData("/gift/" + Token, "/gift/***")]
    [InlineData("/me/booking/1", "/me/booking/1")]
    [InlineData("/club/" + Token, "/club/" + Token)]
    [InlineData("/s/breath/b", "/s/breath/b")]
    public void OnlyTheTokenIsMasked(string address, string expected) => Assert.Equal(expected, SecretPathRedactionEnricher.Redact(address));

    [Fact]
    public void ARequestSpan_LeavesForTheExporterWithoutTheToken()
    {
        using var span = new Activity("GET /b/{Token}");
        span.SetTag("url.path", $"/b/{Token}").SetTag("http.target", $"/b/return/{Token}");

        new SecretPathActivityProcessor().OnEnd(span);

        Assert.Equal("/b/***", span.GetTagItem("url.path"));
        Assert.Equal("/b/return/***", span.GetTagItem("http.target"));
    }

    [Theory]
    [InlineData("/b/" + Token)]
    [InlineData("/b/return/" + Token)]
    [InlineData("/b/expired")]
    public void TheGuestBookingLink_CarriesNoAnalytics(string path) => Assert.Equal(AnalyticsRouteKind.None, AnalyticsRoutes.KindOf(path));

    [Fact]
    public void ARouteThatMerelyStartsWithB_StillCarriesTheApp() => Assert.Equal(AnalyticsRouteKind.App, AnalyticsRoutes.KindOf("/booking/1"));
}
