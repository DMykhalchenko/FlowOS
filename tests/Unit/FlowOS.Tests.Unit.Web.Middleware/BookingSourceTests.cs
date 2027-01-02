// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.Web.Embed;
using FlowOS.Web.Presentation;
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

    // DEC-341/342 (#7635) — a frame with no source of the studio's own came in by the studio's widget.
    [Fact]
    public void TheWidget_WithNoCampaignOfTheStudios_IsMarkedAsTheWidget()
    {
        var attribution = WidgetAttribution.From(null, " ", null, null, null, null);

        Assert.Equal(("widget", "flowos"), (attribution!.Value.UtmSource, attribution.Value.UtmMedium));
        Assert.Equal("widget · flowos", BookingSource.Describe(attribution));
    }

    [Fact]
    public void TheWidget_KeepsTheStudiosOwnSource_AndAddsNoMark()
    {
        var attribution = WidgetAttribution.From("newsletter", null, "spring", null, null, null);

        Assert.Equal(("newsletter", null, "spring"), (attribution!.Value.UtmSource, attribution.Value.UtmMedium, attribution.Value.UtmCampaign));
        Assert.Equal("newsletter · spring", BookingSource.Describe(attribution));
    }

    [Theory]
    [InlineData("qr", null, "qr · flowos")]
    [InlineData("qr", "spring", "qr · flowos · spring")]
    [InlineData("maps", null, "maps · flowos")]
    [InlineData("story", null, "story · flowos")]
    public void AFlowOSEntryPoint_SaysSo(string source, string? campaign, string expected) =>
        Assert.Equal(expected, BookingSource.Describe(AttributionInfo.Capture(source, "flowos", campaign, null, null, null)));

    [Theory]
    [InlineData(null, null, "qr", "flowos")]
    [InlineData(" ", "email", "qr", "email")]
    [InlineData("newsletter", null, "newsletter", null)]
    [InlineData("newsletter", "email", "newsletter", "email")]
    public void TheMark_FillsOnlyWhatTheOwnerLeftEmpty(string? source, string? medium, string expectedSource, string? expectedMedium) =>
        Assert.Equal((expectedSource, expectedMedium), EntryPointLinks.FillEmpty(source, medium, EntryPointLinks.Qr));

    [Theory]
    [InlineData("https://flowos.in.ua/s/dykhannia", "https://flowos.in.ua/s/dykhannia?utm_source=link&utm_medium=flowos")]
    [InlineData("/events/1/book", "/events/1/book?utm_source=link&utm_medium=flowos")]
    [InlineData("https://flowos.in.ua/s/dykhannia?lang=en", "https://flowos.in.ua/s/dykhannia?lang=en&utm_source=link&utm_medium=flowos")]
    public void Mark_AppendsAfterWhatTheQueryHolds(string url, string expected) =>
        Assert.Equal(expected, EntryPointLinks.Mark(url, EntryPointLinks.Link));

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
