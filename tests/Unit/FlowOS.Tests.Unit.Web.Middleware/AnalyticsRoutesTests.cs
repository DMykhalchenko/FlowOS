using FlowOS.Web.Analytics;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

public sealed class AnalyticsRoutesTests
{
    [Theory]
    [InlineData("/")]
    [InlineData("/pricing")]
    [InlineData("/partners")]
    [InlineData("/practitioners")]
    [InlineData("/bring-flowos")]
    [InlineData("/privacy")]
    [InlineData("/offer")]
    [InlineData("/refund-policy")]
    [InlineData("/terms")]
    [InlineData("/data-deletion")]
    [InlineData("/contacts")]
    [InlineData("/feedback")]
    [InlineData("/Pricing/")]
    [InlineData("/classes")]
    [InlineData("/classes/kyiv")]
    [InlineData("/classes/kyiv/yoga")]
    [InlineData("/classes/kyiv/yoga/podil")]
    [InlineData("/Classes/Kyiv/")]
    [InlineData("/guides")]
    [InlineData("/guides/how-to-choose-a-yoga-class")]
    public void MarketingAndLegalRoutes_MayCarryTheTagLayer(string path) =>
        Assert.True(AnalyticsRoutes.IsMarketing(new PathString(path)));

    [Theory]
    [InlineData("/me/feed")]
    [InlineData("/me/event/3f2c1b9e-0000-0000-0000-000000000000")]
    [InlineData("/admin/schedule")]
    [InlineData("/practitioner/schedule")]
    [InlineData("/s/studio")]
    [InlineData("/s/studio/book/3f2c1b9e-0000-0000-0000-000000000000")]
    [InlineData("/p/teacher")]
    [InlineData("/help")]
    [InlineData("/embed/s/studio")]
    [InlineData("/embed/v2")]
    [InlineData("/account/sign-in")]
    [InlineData("/platform")]
    [InlineData("/discover")]
    [InlineData("/s/studio/classes")]
    [InlineData("/classesx")]
    [InlineData("/guidesx/a")]
    [InlineData("/me/classes")]
    [InlineData("/pages/syntez/tsiny")]
    [InlineData("/events/3f2c1b9e-0000-0000-0000-000000000000/book")]
    [InlineData("/invite/some-token")]
    public void AppStorefrontBookingAndEmbedRoutes_NeverCarryIt(string path) =>
        Assert.False(AnalyticsRoutes.IsMarketing(new PathString(path)));

    [Theory]
    [InlineData("/", AnalyticsRouteKind.Marketing)]
    [InlineData("/practitioners", AnalyticsRouteKind.Marketing)]
    [InlineData("/me/feed", AnalyticsRouteKind.App)]
    [InlineData("/calendar", AnalyticsRouteKind.App)]
    [InlineData("/admin/schedule/new", AnalyticsRouteKind.App)]
    [InlineData("/practitioner/schedule", AnalyticsRouteKind.App)]
    [InlineData("/s", AnalyticsRouteKind.None)]
    [InlineData("/s/studio", AnalyticsRouteKind.None)]
    [InlineData("/s/studio/book/3f2c1b9e-0000-0000-0000-000000000000", AnalyticsRouteKind.None)]
    [InlineData("/p/teacher", AnalyticsRouteKind.None)]
    [InlineData("/help", AnalyticsRouteKind.None)]
    [InlineData("/help/articles/x", AnalyticsRouteKind.None)]
    [InlineData("/embed/s/studio", AnalyticsRouteKind.None)]
    [InlineData("/classes", AnalyticsRouteKind.Marketing)]
    [InlineData("/classes/kyiv/yoga", AnalyticsRouteKind.Marketing)]
    [InlineData("/guides/how-to-choose-a-yoga-class", AnalyticsRouteKind.Marketing)]
    [InlineData("/s/studio/classes", AnalyticsRouteKind.None)]
    [InlineData("/pages/syntez/tsiny", AnalyticsRouteKind.None)]
    [InlineData("/events/3f2c1b9e-0000-0000-0000-000000000000/book", AnalyticsRouteKind.None)]
    [InlineData("/invite/some-token", AnalyticsRouteKind.None)]
    [InlineData("/pages/syntez/pershyi-vizyt", AnalyticsRouteKind.None)]
    [InlineData("/pagesx/a", AnalyticsRouteKind.App)]
    public void KindOf_SeparatesMarketingFromTheAppFromTheUntagged(string path, AnalyticsRouteKind expected) =>
        Assert.Equal(expected, AnalyticsRoutes.KindOf(new PathString(path)));

    [Theory]
    [InlineData("/pricing")]
    [InlineData("/practitioners")]
    public void ASegmentPrefixIsNotAStringPrefix(string path) =>
        Assert.Equal(AnalyticsRouteKind.Marketing, AnalyticsRoutes.KindOf(new PathString(path)));
}
