// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// The space's alarm banner (board MainAlarm, D16-A2, #7362): the title, what the space does, and «Маршрут» only when there is somewhere to search from.
public sealed class SpaceAlarmBannerTests : FlowOSTestContext
{
    [Fact]
    public void WithASubAndARoute_DrawsTitleSubAndThePill()
    {
        var cut = Render<SpaceAlarmBanner>(p => p
            .Add(c => c.Title, "Тривога · 12:20").Add(c => c.Sub, "Пауза · укриття 3 хв").Add(c => c.RouteUrl, "https://maps.example/q").Add(c => c.RouteLabel, "Маршрут"));

        Assert.Equal("alert", cut.Find("[data-testid=space-alarm-banner]").GetAttribute("role"));
        Assert.Contains("Тривога · 12:20", cut.Find(".sab-title").TextContent);
        Assert.Contains("Пауза · укриття 3 хв", cut.Find(".sab-sub").TextContent);
        Assert.Equal("https://maps.example/q", cut.Find(".sab-route").GetAttribute("href"));
    }

    [Fact]
    public void WithoutASubOrARoute_DrawsOnlyTheTitle()
    {
        var cut = Render<SpaceAlarmBanner>(p => p.Add(c => c.Title, "Тривога · 12:20").Add(c => c.RouteLabel, "Маршрут"));

        Assert.Empty(cut.FindAll(".sab-sub"));
        Assert.Empty(cut.FindAll(".sab-route"));
    }
}
