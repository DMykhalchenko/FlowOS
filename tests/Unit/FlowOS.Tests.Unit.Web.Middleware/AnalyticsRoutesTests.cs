using FlowOS.Web.Analytics;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

public sealed class AnalyticsRoutesTests
{
    [Theory]
    [InlineData("/")]
    [InlineData("/pricing")]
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
    [InlineData("/embed/s/studio")]
    [InlineData("/embed/v2")]
    [InlineData("/account/sign-in")]
    [InlineData("/platform")]
    [InlineData("/discover")]
    public void AppStorefrontBookingAndEmbedRoutes_NeverCarryIt(string path) =>
        Assert.False(AnalyticsRoutes.IsMarketing(new PathString(path)));
}
