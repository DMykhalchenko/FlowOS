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
}
