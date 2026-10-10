// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.Web.Embed;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// #7256 — where a booking came from: what the widget records, and the one line a host reads.
public sealed class BookingSourceTests
{
    [Fact]
    public void NoAttribution_IsNoLine() => Assert.Null(BookingSource.Describe(null));

    [Theory]
    [InlineData("instagram", "blogger_x", "studio.example", "instagram · blogger_x")]
    [InlineData("instagram", null, "studio.example", "instagram")]
    [InlineData(null, "spring", "studio.example", "spring")]
    [InlineData(null, null, "studio.example", "studio.example")]
    public void TheCampaignLeads_AndTheReferringSiteIsTheFallback(string? source, string? campaign, string? host, string expected) =>
        Assert.Equal(expected, BookingSource.Describe(AttributionInfo.Capture(source, "social", campaign, null, null, host)));

    [Fact]
    public void AMediumAlone_IsNothingAHostCanRead() =>
        Assert.Null(BookingSource.Describe(AttributionInfo.Capture(null, "cpc", null, null, null, null)));

    [Fact]
    public void TheWidget_NamesTheStudiosSiteAsTheReferrer_ByHostOnly()
    {
        var attribution = WidgetAttribution.From("instagram", "social", "blogger_x", null, null, "https://studio.example:8443");

        Assert.Equal(("instagram", "social", "blogger_x", "studio.example"),
            (attribution!.Value.UtmSource, attribution.Value.UtmMedium, attribution.Value.UtmCampaign, attribution.Value.ReferrerHost));
    }

    [Fact]
    public void TheWidget_OnASiteTheStudioDidNotDeclare_RecordsNoReferrer()
    {
        var attribution = WidgetAttribution.From("instagram", null, null, null, null, confirmedHostOrigin: null);

        Assert.Equal("instagram", attribution!.Value.UtmSource);
        Assert.Null(attribution.Value.ReferrerHost);
    }

    [Fact]
    public void TheWidget_WithNoCampaignAndNoDeclaredSite_RecordsNothing() =>
        Assert.Null(WidgetAttribution.From(null, " ", null, null, null, null));

    // #7263 — a hand-off link carries what the frame knew, so the full booking page records the same source.
    [Fact]
    public void AHandOff_CarriesTheCampaignAndTheStudiosSite_Escaped()
    {
        var attribution = WidgetAttribution.From("insta gram", null, "spring&sale", null, null, "https://studio.example");

        Assert.Equal("?utm_source=insta%20gram&utm_campaign=spring%26sale&fos_ref=studio.example", WidgetAttribution.HandOffQuery(attribution));
    }

    [Fact]
    public void AHandOff_WithNothingToSay_AddsNothingToTheLink() =>
        Assert.Equal(string.Empty, WidgetAttribution.HandOffQuery(null));

    // A text guard, because there is no JavaScript test runner in this repo: the page's first-touch capture
    // must read the parameter the link writes. The behaviour is exercised by probe-7263-handoff-attribution.js.
    [Fact]
    public void TheFirstTouchCapture_ReadsTheSiteAHandOffNames_AndARealReferrerStillWins()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
            dir = dir.Parent;
        var script = File.ReadAllText(Path.Combine(dir!.FullName, "src/Web/FlowOS.Web/wwwroot/js/attribution.js"));

        Assert.Contains($"referrerHost: referrerHost() || params.get('{WidgetAttribution.HandOffSiteParameter}')", script, StringComparison.Ordinal);
    }
}
