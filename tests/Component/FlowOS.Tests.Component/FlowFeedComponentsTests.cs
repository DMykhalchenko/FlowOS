using FlowOS.Web.Components.Shared;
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
    public void Toolbar_IsSearchOnly_AndCarriesNoCreate()
    {
        var cut = Render<FlowFeedToolbar>();

        Assert.DoesNotContain("ftb-create", cut.Markup);
        Assert.DoesNotContain("ftb-sheet", cut.Markup);
        Assert.DoesNotContain("ftb-scrim", cut.Markup);
        Assert.DoesNotContain("Create", cut.Markup);
        Assert.DoesNotContain("Створити", cut.Markup);
    }

    [Fact]
    public void Toolbar_SearchOpensOnDemand_ForEveryFeed()
    {
        var cut = Render<FlowFeedToolbar>();

        // Collapsed behind the лупа until asked for — the same for a consumer and a creator now, because
        // there is no «Створити» left for the bar to make room for.
        Assert.DoesNotContain("lf-input", cut.Markup);
        Assert.Contains("ftb-icon", cut.Markup);

        cut.Find(".ftb-icon").Click();

        // #1886 — the expanded field is the ratified FlowLineField (leading icon + FlowLineField),
        // not a raw <input>.
        Assert.Contains("lf-input", cut.Markup);
    }

    // #6140 — the switch's slot is ALWAYS rendered (§3332), inert (disabled) when the caller passes no
    // HasTimelineAxis, so the toolbar's own default is safe on a cell with no «зараз» axis.
    [Fact]
    public void Toolbar_ShowPastSwitch_DefaultsToInert()
    {
        var cut = Render<FlowFeedToolbar>();

        var sw = cut.Find(".ftb-sw");
        Assert.True(sw.HasAttribute("disabled"));
        Assert.Equal("true", sw.GetAttribute("aria-disabled"));
        Assert.Equal("true", sw.GetAttribute("aria-checked")); // ShowPast defaults true
    }

    // #6140 — the inert switch must not invoke the callback even if somehow clicked (ToggleShowPast
    // guards on HasTimelineAxis, not just the disabled attribute, per the component's own code comment).
    [Fact]
    public void Toolbar_ShowPastSwitch_InteractiveWhenHasTimelineAxis()
    {
        var toggled = new List<bool>();
        var cut = Render<FlowFeedToolbar>(ps => ps
            .Add(p => p.HasTimelineAxis, true)
            .Add(p => p.ShowPast, true)
            .Add(p => p.OnShowPastChanged, v => toggled.Add(v)));

        var sw = cut.Find(".ftb-sw");
        Assert.False(sw.HasAttribute("disabled"));

        sw.Click();

        Assert.Equal([false], toggled);
    }

    // #6167 — the switch used to carry only an aria-label, with no sighted-user text anywhere; it now
    // gets a visible caption matching the toolbar's own established treatment for the search icon.
    [Fact]
    public void Toolbar_ShowPastSwitch_HasVisibleCaption()
    {
        var cut = Render<FlowFeedToolbar>();

        Assert.Contains("ftb-sw-label", cut.Markup);
        Assert.Contains("Show past", cut.Markup);
    }

}
