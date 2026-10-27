using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Component;

// F1c — the Стрічка ring + feed toolbar (component-canon §6a).
public sealed class FlowFeedComponentsTests : FlowOSTestContext
{
    private static readonly IReadOnlyList<FlowFeedTab> ThreeTabs =
    [
        new("actual", "Актуальне", 4),
        new("schedule", "Розклад", null),
        new("studio", "Студія", 2),
    ];

    [Fact]
    public void Strip_RendersEveryTabAsPlainText_WithTheActiveOneMarked()
    {
        var cut = Render<FlowFeedGroupBar>(ps => ps
            .Add(p => p.Tabs, ThreeTabs)
            .Add(p => p.ActiveId, "schedule"));

        var tabs = cut.FindAll(".fgb-tab");
        Assert.Equal(["Актуальне", "Розклад", "Студія"], tabs.Select(t => t.QuerySelector(".fgb-label")!.TextContent));
        var active = cut.FindAll(".fgb-tab--active");
        Assert.Single(active);
        Assert.Equal("Розклад", active[0].QuerySelector(".fgb-label")!.TextContent);
        Assert.Equal("page", active[0].GetAttribute("aria-current"));
    }

    // Owner 2026-10-22 (P0 «Оболочка», boards Payments / DeskSpace): the strip is three text tabs, not the ring carousel.
    [Fact]
    public void Strip_IsNotTheRingCarousel()
    {
        var cut = Render<FlowFeedGroupBar>(ps => ps
            .Add(p => p.Tabs, ThreeTabs)
            .Add(p => p.ActiveId, "schedule"));

        Assert.NotEmpty(cut.FindAll(".fgb-tab"));     // the positive half: the strip IS on screen
        Assert.Empty(cut.FindAll(".fr"));
        Assert.Empty(cut.FindAll(".fgb-dots"));
    }

    [Fact]
    public void Strip_ShowsAnUnreadCount_OnlyWhenThereIsOne()
    {
        var cut = Render<FlowFeedGroupBar>(ps => ps
            .Add(p => p.Tabs, ThreeTabs)
            .Add(p => p.ActiveId, "schedule"));

        Assert.Equal(["4", "2"], cut.FindAll(".fgb-count").Select(c => c.TextContent));
    }

    [Fact]
    public void Strip_ActivatingATab_RaisesItsId()
    {
        string? raised = null;
        var cut = Render<FlowFeedGroupBar>(ps => ps
            .Add(p => p.Tabs, ThreeTabs)
            .Add(p => p.ActiveId, "schedule")
            .Add(p => p.OnActivate, id => raised = id));

        cut.FindAll(".fgb-tab")[2].Click();

        Assert.Equal("studio", raised);
    }
}
