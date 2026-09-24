using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// #4800 — the two-level ring (component-canon §6a-group). A practitioner's ring resolved to 19 cells on
// a control that moves ONE cell per ratchet, so «Клієнти» was eight ratchets from «Актуальне». The cells
// are now partitioned into sections: the top ring carries one cell per section, and a section's ring wraps
// THROUGH its parent, so the way back sits at the seam and needs no gesture that does not already exist.
//
// The state machine lives in FlowFeedGroupBar, not in FlowRing — the primitive stays flat and stateless
// about levels — so this is where it is asserted.
public sealed class FeedRingSectionTests : FlowOSTestContext
{
    private static readonly FlowRingSection Community = new("community", "Спільнота");
    private static readonly FlowRingSection People = new("people", "Люди");
    private static readonly FlowRingSection Money = new("money", "Фінанси");
    private static readonly FlowRingSection Classes = new("classes", "Заняття");

    // The shape FeedGroupPolicy emits: each section's cells contiguous, in top-ring order, the
    // section-less anchor sitting between them at the centre.
    private static readonly IReadOnlyList<FlowFeedTab> Sectioned =
    [
        new("content", "Сторінки", Section: Community),
        new("discover", "Досліджуй", Section: Community),
        new("clients", "Клієнти", 6, People),
        new("waitlist", "Черга", 2, People),
        new("actual", "Актуальне", 4),
        new("payments", "Оплати", 3, Money),
        new("orders", "Замовлення", Section: Money),
        new("slots", "Заняття", Section: Classes),
        new("studio", "Студія", Section: Classes),
    ];

    private static readonly IReadOnlyList<FlowFeedTab> Flat =
    [
        new("discover", "Досліджуй"),
        new("actual", "Актуальне", 4),
        new("favorites", "Обране"),
    ];

    [Fact]
    public void TopRing_CarriesSections_NotEveryFeedGroup()
    {
        var cut = RenderBar(Sectioned, "actual");

        // Nine feed groups, five top-ring cells — and the three on screen are the anchor between the two
        // sections ranked next to it, exactly as the flat ring showed the two busiest CELLS (#2902).
        Assert.Equal("Актуальне", cut.Find(".fr-active-label").TextContent);
        Assert.Equal(5, cut.FindAll(".fgb-dot").Count);

        var peeks = cut.FindAll(".fr-peek-label").Select(e => e.TextContent).ToArray();
        Assert.Contains("Люди", peeks);
        Assert.Contains("Фінанси", peeks);

        // A section cell names the section, never one of its members.
        Assert.DoesNotContain("Клієнти", cut.Markup);
        Assert.DoesNotContain("Оплати", cut.Markup);
    }

    [Fact]
    public void SectionCell_CarriesTheDescendCue_OnAPeekToo()
    {
        // The cue follows #3992's rule for every other decoration: per cell, peeks included. A section you
        // have not ratcheted to yet must already show that it opens, or the affordance arrives too late.
        var cut = RenderBar(Sectioned, "actual");

        Assert.Equal(2, cut.FindAll(".fr-peek .fr-nav--in").Count);
        Assert.Empty(cut.FindAll(".fr-nav--up"));
    }

    [Fact]
    public void SectionCell_SumsItsCellsCounts()
    {
        // §6a's "label + count only" holds at both levels: «Люди» carries Клієнти(6) + Черга(2).
        var cut = RenderBar(Sectioned, "actual");

        var counts = cut.FindAll(".fr-count").Select(e => e.TextContent).ToArray();
        Assert.Contains("8", counts);
    }

    [Fact]
    public void Descending_ActivatesTheSectionsHighestRankedCell()
    {
        var activated = new List<string>();
        var cut = RenderBar(Sectioned, "actual", activated.Add);

        cut.Find(".fr-next").Click();   // «Фінанси»

        // A ring cell always names a live feed, so descending is never a state where the ring has moved
        // and the surface below has not.
        Assert.Equal(["payments"], activated);
    }

    [Fact]
    public void SectionRing_WrapsThroughItsParent_ReachableFromEitherEnd()
    {
        // Start on the anchor: with «Оплати» active the TOP ring already lights «Фінанси», and its next peek
        // is the section AFTER it — descending is something you do from a neighbour, never from inside.
        var cut = RenderBar(Sectioned, "actual");
        cut.Find(".fr-next").Click();                       // descend «Фінанси»
        cut.Render(ps => ps.Add(p => p.ActiveId, "payments"));

        // Inside «Фінанси» = Оплати · Замовлення · ⌃Фінанси, wrapping. From the first cell the parent is one
        // ratchet BACK — which is the "scroll past the edge and you are out" the request asked for.
        Assert.Equal("Оплати", cut.Find(".fr-active-label").TextContent);
        var back = cut.Find(".fr-prev");
        Assert.Equal("Фінанси", back.QuerySelector(".fr-peek-label")!.TextContent);
        Assert.NotNull(back.QuerySelector(".fr-nav--up"));
    }

    [Fact]
    public void Returning_RestoresTheTopRing_AndDoesNotChangeTheFeed()
    {
        var activated = new List<string>();
        var cut = RenderBar(Sectioned, "actual", activated.Add);

        cut.Find(".fr-next").Click();                       // descend «Фінанси» → activates «Оплати»
        cut.Render(ps => ps.Add(p => p.ActiveId, "payments"));
        activated.Clear();

        cut.Find(".fr-prev").Click();                       // ratchet past the edge → ⌃Фінанси

        // Return is navigation, not a content switch: nothing new is activated, and the top ring lights
        // the section holding what is still on screen.
        Assert.Empty(activated);
        Assert.Equal("Фінанси", cut.Find(".fr-active-label").TextContent);
        Assert.NotNull(cut.Find(".fr-active").QuerySelector(".fr-nav--in"));
    }

    [Fact]
    public void ReEnteringASection_LandsOnTheCellLastReadThere()
    {
        var activated = new List<string>();
        var cut = RenderBar(Sectioned, "actual", activated.Add);

        // Into «Фінанси», move to «Замовлення», come back out.
        cut.Find(".fr-next").Click();
        cut.Render(ps => ps.Add(p => p.ActiveId, "payments"));
        cut.Find(".fr-next").Click();
        cut.Render(ps => ps.Add(p => p.ActiveId, "orders"));
        cut.Find(".fr-next").Click();                       // ⌃Фінанси sits after «Замовлення»

        // Ratchet away along the top ring, then back into «Фінанси».
        cut.Find(".fr-prev").Click();                       // → «Актуальне»
        cut.Render(ps => ps.Add(p => p.ActiveId, "actual"));
        activated.Clear();
        cut.Find(".fr-next").Click();                       // → «Фінанси» again

        Assert.Equal(["orders"], activated);
    }

    [Fact]
    public void AShortRing_DeclaresNoSections_AndIsExactlyWhatItWas()
    {
        // Grouping is what a ring GROWS INTO. The student's three cells (#2903) declare no section, so the
        // adapter is a pass-through: no cue anywhere, and the cells themselves on the ring.
        var cut = RenderBar(Flat, "actual");

        Assert.Equal("Актуальне", cut.Find(".fr-active-label").TextContent);
        Assert.Empty(cut.FindAll(".fr-nav"));
        Assert.Equal(3, cut.FindAll(".fgb-dot").Count);
        Assert.Contains("Досліджуй", cut.Markup);
        Assert.Contains("Обране", cut.Markup);
    }

    [Fact]
    public void APageDrivenSwitchOutOfAnOpenSection_ClosesIt()
    {
        // The dock's «Стрічка» key returns to the anchor (ShellDockState.RequestFeedHome →
        // FeedPage.GoToAnchorAsync), and a facet switch resets to it too — neither goes through this
        // component. The section stayed open around a feed that was not in it, so the ring marked one of
        // ITS cells aria-selected while the drum showed «Актуальне», which was not on the ring at all.
        var cut = RenderBar(Sectioned, "actual");
        cut.Find(".fr-next").Click();                        // descend «Фінанси»
        cut.Render(ps => ps.Add(p => p.ActiveId, "payments"));
        Assert.Equal("Оплати", cut.Find(".fr-active-label").TextContent);

        cut.Render(ps => ps.Add(p => p.ActiveId, "actual"));  // the page moves the feed itself

        Assert.Equal("Актуальне", cut.Find(".fr-active-label").TextContent);
        Assert.Equal(5, cut.FindAll(".fgb-dot").Count);       // back on the top ring, not inside «Фінанси»
        Assert.Empty(cut.FindAll(".fr-nav--up"));
    }

    [Fact]
    public void ACentredSectionCell_IsActivatable_AndReEntersTheSection()
    {
        // After a return the section you came from is the CENTRE cell, wearing a chevron that says it
        // opens. The centre is inert for every other cell kind — it is what you are already reading — so
        // this one has to be a button, or the glyph promises what the element cannot do.
        var activated = new List<string>();
        var cut = RenderBar(Sectioned, "actual", activated.Add);
        cut.Find(".fr-next").Click();
        cut.Render(ps => ps.Add(p => p.ActiveId, "payments"));
        cut.Find(".fr-prev").Click();                        // ratchet past the edge → back to the top
        activated.Clear();

        var centre = cut.Find(".fr-active");
        Assert.Equal("BUTTON", centre.TagName);
        Assert.NotNull(centre.QuerySelector(".fr-nav--in"));

        centre.Click();
        // Already reading «Оплати», so re-entering asks for nothing new — but it MUST descend.
        Assert.Empty(activated);
        Assert.Equal("Оплати", cut.Find(".fr-active-label").TextContent);
        Assert.Single(cut.FindAll(".fr-nav--up"));
    }

    [Fact]
    public void ACentredLeaf_StaysInert()
    {
        // The exception above is scoped to section cells; the ordinary centre cell keeps being a div.
        var cut = RenderBar(Sectioned, "actual");
        Assert.Equal("DIV", cut.Find(".fr-active").TagName);
    }

    [Fact]
    public void MountingAlreadyInsideASection_OpensIt_InsteadOfShowingTheSectionChip()
    {
        // #5613 — a ?group= deep link (a workspace tile, a notification) can hand this component an
        // ActiveId that already names a leaf inside a section on its very FIRST render, before anything
        // has ever been tapped. _openSectionId defaults to null, so without an auto-descend the ring
        // would show «Фінанси» (the section) as active while the page's real, correct feed is «Оплати» —
        // exactly the reported symptom: "a different, grouped feed tab opens instead of the one that was
        // clicked".
        var cut = RenderBar(Sectioned, "payments");

        Assert.Equal("Оплати", cut.Find(".fr-active-label").TextContent);
        Assert.NotNull(cut.Find(".fr-prev").QuerySelector(".fr-nav--up"));
    }

    [Fact]
    public void ARerenderAfterReturning_WithTheSameActiveId_DoesNotReopenTheSection()
    {
        // The fix above must not undo Return (#4800): after backing out of a section, ActiveId still
        // names a leaf inside it (Return "changes the ring, never the feed"), and the page can re-render
        // for reasons that have nothing to do with feed navigation — a count ticking, an unrelated
        // parameter — passing that SAME ActiveId again. That must not immediately re-descend.
        var activated = new List<string>();
        var cut = RenderBar(Sectioned, "actual", activated.Add);

        cut.Find(".fr-next").Click();                       // descend «Фінанси» → activates «Оплати»
        cut.Render(ps => ps.Add(p => p.ActiveId, "payments"));
        cut.Find(".fr-prev").Click();                        // ratchet past the edge → return to top

        cut.Render(ps => ps.Add(p => p.ActiveId, "payments")); // an unrelated re-render, ActiveId unchanged

        Assert.Equal("Фінанси", cut.Find(".fr-active-label").TextContent);
        Assert.Empty(cut.FindAll(".fr-nav--up"));
    }

    private Bunit.IRenderedComponent<FlowFeedGroupBar> RenderBar(
        IReadOnlyList<FlowFeedTab> tabs, string activeId, Action<string>? onActivate = null)
        => Render<FlowFeedGroupBar>(ps =>
        {
            ps.Add(p => p.Tabs, tabs);
            ps.Add(p => p.ActiveId, activeId);
            ps.Add(p => p.AnchorId, "actual");
            if (onActivate is not null)
                ps.Add(p => p.OnActivate, onActivate);
        });
}
