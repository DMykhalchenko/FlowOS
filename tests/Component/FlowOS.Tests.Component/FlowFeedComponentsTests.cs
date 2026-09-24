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
    public void Ring_CentresActive_AndPeeksNeighbours()
    {
        var cut = Render<FlowFeedGroupBar>(ps => ps
            .Add(p => p.Tabs, ThreeTabs)
            .Add(p => p.ActiveId, "schedule"));

        Assert.Contains("fr-active", cut.Markup);
        Assert.Contains("Розклад", cut.Markup);          // active centred
        Assert.Contains("Актуальне", cut.Markup);        // prev peek (wraps)
        Assert.Contains("Студія", cut.Markup);           // next peek
        Assert.Contains("fr-prev", cut.Markup);
        Assert.Contains("fr-next", cut.Markup);
    }

    [Fact]
    public void Ring_SingleTab_HasNoPeeks()
    {
        var cut = Render<FlowFeedGroupBar>(ps => ps
            .Add(p => p.Tabs, new[] { new FlowFeedTab("actual", "Актуальне", 1) })
            .Add(p => p.ActiveId, "actual"));

        Assert.Contains("fr-active", cut.Markup);
        Assert.DoesNotContain("fr-peek", cut.Markup);
    }

    // #1984-adjacent regression: FlowFeedGroupBar forwarded ActiveId to FlowRing as `ActiveId="ActiveId"`
    // (no @), which Razor compiles as the literal string "ActiveId" rather than the parameter's value.
    // FlowRing's IndexOf never matched, so it silently fell back to index 0 — the ring always centred
    // the *first* tab regardless of ActiveId, decoupled from whatever feed group was actually active.
    // `Assert.Contains(label, cut.Markup)` in the test above doesn't catch this: all three labels are
    // present in the markup (active + both peeks) regardless of which one is centred.
    [Fact]
    public void ActiveTab_IsTheOneCentredInTheRing_NotJustTheFirst()
    {
        var cut = Render<FlowFeedGroupBar>(ps => ps
            .Add(p => p.Tabs, ThreeTabs)
            .Add(p => p.ActiveId, "schedule"));

        Assert.Equal("Розклад", cut.Find(".fr-active-label").TextContent);
    }

    // #2904 — the position-indicator dots: one per resolved cell, so the side-fade doesn't read as
    // «that's all» on a long ring. The anchor («Актуальне») dot and the active dot carry their own marks.
    [Fact]
    public void Dots_RenderOnePerTab_WithAnchorAndActiveMarked()
    {
        var cut = Render<FlowFeedGroupBar>(ps => ps
            .Add(p => p.Tabs, ThreeTabs)
            .Add(p => p.ActiveId, "schedule")
            .Add(p => p.AnchorId, "actual"));

        Assert.Equal(3, cut.FindAll(".fgb-dot").Count);          // one per cell — the density cue
        Assert.Single(cut.FindAll(".fgb-dot--anchor"));          // «Актуальне» is the single anchor dot
        Assert.Single(cut.FindAll(".fgb-dot--on"));              // the active cell's dot is filled

        // The anchor dot and the active dot are DIFFERENT dots here (active = schedule, anchor = actual).
        var anchor = cut.Find(".fgb-dot--anchor");
        Assert.DoesNotContain("fgb-dot--on", anchor.GetAttribute("class"));
    }

    [Fact]
    public void Dots_AnchorAndActive_AreTheSameDot_WhenActualIsActive()
    {
        var cut = Render<FlowFeedGroupBar>(ps => ps
            .Add(p => p.Tabs, ThreeTabs)
            .Add(p => p.ActiveId, "actual")
            .Add(p => p.AnchorId, "actual"));

        var anchor = cut.Find(".fgb-dot--anchor");
        Assert.Contains("fgb-dot--on", anchor.GetAttribute("class")); // fully lit: anchor AND active
    }

    // A single-cell ring (a student before any follows, or a lone facet) needs no density cue — the dots
    // row is suppressed rather than showing one lonely dot.
    [Fact]
    public void Dots_Suppressed_WhenSingleTab()
    {
        var cut = Render<FlowFeedGroupBar>(ps => ps
            .Add(p => p.Tabs, new[] { new FlowFeedTab("actual", "Актуальне", 1) })
            .Add(p => p.ActiveId, "actual")
            .Add(p => p.AnchorId, "actual"));

        Assert.Empty(cut.FindAll(".fgb-dots"));
    }

    // #2497 — the toolbar is SEARCH ONLY now. «Створити» used to live here and open its own scrim +
    // sheet, rendered inside the feed's FlowMasterDetail master: a new stacking context, so the sheet sat
    // UNDER the nav-dock whatever z-index it declared (component-canon §6b now forbids it — a detail sheet
    // must not open another sheet; the third instance of that trap in two days). It was also a SECOND
    // create affordance beside the law-abiding CreateMenu, which rendered only on an EMPTY feed — so a
    // creator with any classes at all could reach the event-type picker only through the broken one, and
    // the owner could not find how to create a recurring class at all.
    //
    // The tests this replaces asserted the retired sheet's chrome. Keeping them would have kept the trap
    // alive in the suite alone.
    [Fact]
    public void Toolbar_CarriesNoCreate_AndNoSearch()
    {
        var cut = Render<FlowFeedToolbar>(ps => ps.Add(p => p.HasTimelineAxis, true));

        Assert.DoesNotContain("ftb-create", cut.Markup);
        Assert.DoesNotContain("ftb-sheet", cut.Markup);
        Assert.DoesNotContain("ftb-scrim", cut.Markup);
        Assert.DoesNotContain("Create", cut.Markup);
        Assert.DoesNotContain("Створити", cut.Markup);
        // #6172 — the search moved to the top-bar (FlowHeaderSearch); the plate no longer holds one.
        Assert.DoesNotContain("lf-input", cut.Markup);
        Assert.DoesNotContain("ftb-icon", cut.Markup);
    }

    // #6172 — owner ruling 2026-09-24: on a cell with no «зараз» axis the plate is EMPTY (same height,
    // no control), not an inert control — an inert control reading as a working one is what #6167 was
    // filed about. The plate itself still renders: its presence is a geometry decision (#3332).
    [Fact]
    public void Toolbar_WithoutTimelineAxis_IsAnEmptyPlate()
    {
        var cut = Render<FlowFeedToolbar>();

        var plate = cut.Find(".ftb");
        Assert.Empty(plate.Children);
    }

    [Fact]
    public void Toolbar_WithTimelineAxis_OffersTheThreePeriods_WithAllActiveByDefault()
    {
        var cut = Render<FlowFeedToolbar>(ps => ps.Add(p => p.HasTimelineAxis, true));

        var segments = cut.FindAll(".ftb .seg-item");
        Assert.Equal(["Today", "Week", "All"], segments.Select(e => e.TextContent.Trim()));
        Assert.Equal("true", segments[2].GetAttribute("aria-checked"));
        Assert.Equal("Period", cut.Find(".ftb [role=radiogroup]").GetAttribute("aria-label"));
    }

    [Fact]
    public void Toolbar_ChoosingASegment_ReportsItsPeriod()
    {
        var chosen = new List<FeedPeriod>();
        var cut = Render<FlowFeedToolbar>(ps => ps
            .Add(p => p.HasTimelineAxis, true)
            .Add(p => p.OnPeriodChanged, v => chosen.Add(v)));

        cut.FindAll(".ftb .seg-item")[1].Click();
        cut.FindAll(".ftb .seg-item")[0].Click();

        Assert.Equal([FeedPeriod.Week, FeedPeriod.Today], chosen);
    }

}
