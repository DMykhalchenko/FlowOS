using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace FlowOS.Tests.Component;

public sealed class ActualSoonBannerTests : FlowOSTestContext
{
    private IRenderedComponent<ActualSoonBanner> RenderBanner(
        string? routeUrl = "https://maps.example/route", EventCallback? onOpen = null, EventCallback? onHide = null, bool joinOpen = false, string? joinOpensLine = null, EventCallback? onJoin = null) =>
        Render<ActualSoonBanner>(p =>
        {
            p.Add(x => x.Minutes, 45);
            p.Add(x => x.Title, "Вечірня віньяса");
            p.Add(x => x.Sub, "19:00 · Світлий зал");
            p.Add(x => x.RouteUrl, routeUrl);
            p.Add(x => x.JoinOpen, joinOpen);
            p.Add(x => x.JoinOpensLine, joinOpensLine);
            if (onOpen is { } open)
                p.Add(x => x.OnOpen, open);
            if (onHide is { } hide)
                p.Add(x => x.OnHide, hide);
            if (onJoin is { } join)
                p.Add(x => x.OnJoin, join);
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
    public void OnlineInsideTheJoinWindow_OffersJoinInsteadOfTheRoute_AndJoinOpensTheClass()
    {
        var opened = 0;
        var cut = RenderBanner(routeUrl: null, joinOpen: true, onOpen: EventCallback.Factory.Create(this, () => opened++));

        Assert.Empty(cut.FindAll("a.soon-route"));
        cut.Find("button.soon-join").Click();

        Assert.Equal("Join", cut.Find("button.soon-join").TextContent);
        Assert.Equal(1, opened);
    }

    // #10414 — with a join handler the pill joins at once and does not merely open the sheet; the strip itself still opens it.
    [Fact]
    public void TheJoinPill_RaisesOnJoin_NotOnOpen_AndTheStripStillOpens()
    {
        var opened = 0;
        var joined = 0;
        var cut = RenderBanner(routeUrl: null, joinOpen: true,
            onOpen: EventCallback.Factory.Create(this, () => opened++), onJoin: EventCallback.Factory.Create(this, () => joined++));

        cut.Find("button.soon-join").Click();

        Assert.Equal(1, joined);
        Assert.Equal(0, opened);

        cut.Find("button.soon-main").Click();

        Assert.Equal(1, opened);
    }

    [Fact]
    public void OnlineBeforeTheJoinWindow_SaysWhenItOpens_WithNoPillAndNoLink()
    {
        var cut = RenderBanner(routeUrl: null, joinOpensLine: "Joining opens at 18:30");

        Assert.Contains("Joining opens at 18:30", cut.Find(".soon-wait").TextContent);
        Assert.Empty(cut.FindAll("button.soon-join"));
        Assert.Empty(cut.FindAll("a"));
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

public sealed class ActualAlarmBannerTests : FlowOSTestContext
{
    [Fact]
    public void SaysTheStateOfTheClass_OffersTheRoute_AndCrossHides()
    {
        var hidden = 0;
        var cut = Render<ActualAlarmBanner>(p =>
        {
            p.Add(x => x.Line, "19:00 Вечірня віньяса — на паузі");
            p.Add(x => x.RouteUrl, "https://maps.example/shelter");
            p.Add(x => x.OnHide, EventCallback.Factory.Create(this, () => hidden++));
        });

        Assert.Equal("Air-raid alert", cut.Find(".alarm-title").TextContent);
        Assert.Equal("19:00 Вечірня віньяса — на паузі", cut.Find(".alarm-line").TextContent);
        Assert.Equal("https://maps.example/shelter", cut.Find("a.alarm-route").GetAttribute("href"));
        cut.Find("button.alarm-hide").Click();
        Assert.Equal(1, hidden);
    }

    [Fact]
    public void WithoutAnAddress_NoRoutePill()
    {
        var cut = Render<ActualAlarmBanner>(p => p.Add(x => x.Line, "x"));

        Assert.Empty(cut.FindAll("a.alarm-route"));
    }
}
