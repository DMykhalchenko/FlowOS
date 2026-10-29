using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace FlowOS.Tests.Component;

public sealed class ActualSoonBannerTests : FlowOSTestContext
{
    private IRenderedComponent<ActualSoonBanner> RenderBanner(string? routeUrl = "https://maps.example/route", EventCallback? onOpen = null, EventCallback? onHide = null) =>
        Render<ActualSoonBanner>(p =>
        {
            p.Add(x => x.Minutes, 45);
            p.Add(x => x.Title, "Вечірня віньяса");
            p.Add(x => x.Sub, "19:00 · Світлий зал");
            p.Add(x => x.RouteUrl, routeUrl);
            if (onOpen is { } open)
                p.Add(x => x.OnOpen, open);
            if (onHide is { } hide)
                p.Add(x => x.OnHide, hide);
        });

    [Fact]
    public void ShowsMinutesLeft_TheName_AndTheTimeWithTheHall()
    {
        var cut = RenderBanner();

        Assert.Equal("45", cut.Find(".soon-num").TextContent);
        Assert.Equal("Вечірня віньяса", cut.Find(".soon-title").TextContent);
        Assert.Equal("19:00 · Світлий зал", cut.Find(".soon-sub").TextContent);
    }

    [Fact]
    public void RoutePill_LinksToTheDirections_AndIsAbsentWithoutAnAddress()
    {
        Assert.Equal("https://maps.example/route", RenderBanner().Find("a.soon-route").GetAttribute("href"));
        Assert.Empty(RenderBanner(routeUrl: null).FindAll("a.soon-route"));
    }

    [Fact]
    public void PressingTheStrip_OpensTheClass_AndPressingTheCross_HidesIt()
    {
        var opened = 0;
        var hidden = 0;
        var cut = RenderBanner(onOpen: EventCallback.Factory.Create(this, () => opened++), onHide: EventCallback.Factory.Create(this, () => hidden++));

        cut.Find("button.soon-main").Click();
        cut.Find("button.soon-hide").Click();

        Assert.Equal(1, opened);
        Assert.Equal(1, hidden);
    }
}
