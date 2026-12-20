// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #7320 (board TabletSplit, D52-L6), #9556 (TabletActualDetail) — from 768 to 1365 the detail panel is 384 px with 12 px around it, and from 1366
// the desktop rule (min(520px, the rest)) stands: the tablet block must not leak above 1366 or the desktop one below 768.
public sealed class FlowMasterDetailTabletWidthCssGuardTests
{
    private static readonly Regex Tablet = new(
        @"@media\s*\(min-width:\s*768px\)\s*and\s*\(max-width:\s*1365\.98px\)\s*\{\s*\.fmd-detail\s*\{\s*flex:\s*0 0 384px;\s*margin:\s*12px 12px 12px 0;\s*\}");

    [Fact]
    public void TabletBand_HoldsThePanelAt384px_AndTheDesktopRuleIsOutsideIt()
    {
        var css = Read();
        Assert.Matches(Tablet, css);
        // The control: the desktop rule is the one that keeps min(520px …) and it sits in the plain ≥768 block, not in the tablet one.
        Assert.Matches(new Regex(@"@media\s*\(min-width:\s*768px\)\s*\{[^@]*flex:\s*0 0 min\(520px,\s*calc\(100% - 356px\)\)"), css);
        Assert.DoesNotMatch(new Regex(@"max-width:\s*1365\.98px\)\s*\{[^@]*520px"), css);
    }

    // The feed lays its own grid while a detail is open (`min(520px …)` for the panel), so the tablet band names the 384 px panel there too (a 396 px column: the panel and its 12 px margin).
    [Fact]
    public void Feed_HoldsItsPanelAt384px_OnTheTabletBand_WhileADetailIsOpen()
    {
        var css = Read("Pages", "Student", "FeedPage.razor.css");
        Assert.Matches(new Regex(@"@media\s*\(min-width:\s*768px\)\s*and\s*\(max-width:\s*1023\.98px\)\s*\{\s*\.me-shell:has\(\.fmd-detail-open\)\s*\{\s*max-width:\s*none;\s*margin-inline:\s*0;\s*grid-template-columns:\s*minmax\(0,\s*1fr\)\s*396px;"), css);
        // The control: the desktop grid keeps min(520px …) in the plain ≥768 block.
        Assert.Matches(new Regex(@"@media\s*\(min-width:\s*768px\)\s*\{\s*\.me-shell:has\(\.fmd-detail-open\)\s*\{\s*display:\s*grid;\s*grid-template-columns:\s*minmax\(0,\s*1fr\)\s*min\(520px"), css);
    }

    // #9556 — with the rail (1024–1365) the feed keeps the same 396 px column for the 384 px panel; from 1366 the plain ≥768 grid (520 px) stands.
    [Fact]
    public void Feed_HoldsItsPanelAt384px_WithTheRail_UpTo1365_WhileADetailIsOpen()
    {
        var css = Read("Pages", "Student", "FeedPage.razor.css");
        Assert.Matches(new Regex(@"@media\s*\(min-width:\s*1024px\)\s*and\s*\(max-width:\s*1365\.98px\)\s*\{\s*\.me-shell:has\(\.fmd-detail-open\)\s*\{\s*grid-template-columns:\s*minmax\(0,\s*1fr\)\s*396px;"), css);
    }

    // #9556 — with the rail (1024–1365) the pinned panel is 384 px, 12 px from the edges; the 520 px panel stays from 1366.
    [Fact]
    public void WithTheRail_ThePinnedPanelIs384px_UpTo1365_And520px_Above()
    {
        var css = Read("Layout", "MainLayout.razor.css");
        Assert.Matches(new Regex(@"@media\s*\(min-width:\s*1024px\)\s*and\s*\(max-width:\s*1365\.98px\)\s*\{\s*\.flow-shell--rail ::deep \.fmd\.fmd-detail-open\s*\{\s*padding-right:\s*396px;\s*\}\s*\.flow-shell--rail ::deep \.fmd\.fmd-detail-open\.fmd-detail-open > \.fmd-detail\s*\{\s*top:\s*12px;\s*right:\s*12px;\s*bottom:\s*12px;\s*width:\s*384px;"), css);
        // The control: the plain rail rule still pins 520 px.
        Assert.Matches(new Regex(@"position:\s*fixed;\s*top:\s*16px;\s*right:\s*16px;\s*bottom:\s*16px;\s*width:\s*520px;"), css);
    }

    // #9556 — the calendar turns the panel into a side sheet by its own container's width, never the window's, and only from 768 px (a phone keeps its sheet).
    [Fact]
    public void TheCalendar_OpensASideSheet_ByItsContainersWidth()
    {
        var css = Read("Pages", "CalendarPage.razor.css");

        Assert.Matches(new Regex(@"\.cal-shell\s*\{\s*container:\s*cal\s*/\s*inline-size;"), css);
        Assert.Matches(new Regex(@"@media \(min-width: 768px\)\s*\{\s*@container cal \(max-width: 1059\.98px\)\s*\{"), css);
        Assert.Contains(".fmd-scrim", css);
    }

    // The bar replaces the dock from 768 px up, not beside it (#9340): while a `.fpa` is in the page the contextual dock and its fade are not drawn,
    // and the bar itself is drawn from the same width — below it the panel is a sheet and the dock carries the keys.
    [Fact]
    public void TheDockStepsAsideForTheBar_FromTheTabletWidthUp()
    {
        var app = File.ReadAllText(WebSources.Resolve(System.IO.Path.Combine(Root(), "src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "app.css")));
        Assert.Matches(new Regex(@"@media\s*\(min-width:\s*768px\)\s*\{\s*body:has\(\.fpa\)\s*:is\(\.dock-wrap\.has-context,\s*\.dock-fade\)\s*\{\s*display:\s*none;"), app);

        var bar = Read("Shared", "FlowPanelActions.razor.css");
        Assert.Matches(new Regex(@"^\s*\.fpa\s*\{\s*display:\s*none;", RegexOptions.Multiline), bar);
        Assert.Matches(new Regex(@"@media\s*\(min-width:\s*768px\)\s*\{\s*\.fpa\s*\{\s*display:\s*block;"), bar);
        // The control: no upper bound is left on the bar, so the 1440 px panel draws it too.
        Assert.DoesNotMatch(new Regex(@"max-width:\s*1023\.98px\)\s*\{\s*\.fpa\s*\{"), bar);
    }

    private static string Root()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        return dir!;
    }

    // #9556 — the panel's ✕ is a tablet-and-up key (a phone closes by swipe), and it gives way to a detail that draws its own.
    [Fact]
    public void ThePanelsX_IsHiddenOnAPhone_ShownFrom768_AndGivesWayToADetailsOwn()
    {
        var css = Read();

        Assert.Matches(@"\.fmd-close\s*\{\s*display:\s*none;", css);
        Assert.Matches(@"@media \(min-width: 768px\)\s*\{\s*\.fmd-close\s*\{\s*display:\s*flex;", css);
        Assert.Contains(".fmd-detail:has(.as-close, .cs-close, .fss-close, .ldf-close) > .fmd-close", css);
    }

    // #9556 — the head of «Актуальне» wraps its actions under the title instead of lying over them (the pills are round keys now, D52-K4; the container-query for their labels went with them).
    [Fact]
    public void TheFeedHead_WrapsItsActions_ByTheHeadsOwnWidth()
    {
        var css = Read("Pages", "Student", "FeedPage.razor.css");

        Assert.Matches(@"\.me-feed-head\s*\{[^}]*flex-wrap:\s*wrap;[^}]*container-type:\s*inline-size;", css);
    }

    // D52-E9 (#8301, boards BookedSheet / EventStudentBooked, DeskEventStudentBooked): a phone detail sheet has the family's grab handle and a 20 px side gutter (the foot pulls out by the same 20),
    // and the booked student's desktop panel draws no ✕ — from 1024 px only, so a tablet keeps its way out.
    [Fact]
    public void PhoneDetailSheet_HasTheGrabHandle_AndA20pxGutter_AndTheBookedPanelHasNoDesktopClose()
    {
        var css = Read();
        Assert.Matches(new Regex(@"\.fmd--sheet\.fmd-detail-open > \.fmd-detail \{[^}]*padding:\s*8px 20px calc\(16px \+ var\(--dock-fade-h\)\)"), css);
        Assert.Matches(new Regex(@"\.fmd--sheet\.fmd-detail-open > \.fmd-detail::before \{[^}]*width:\s*36px;\s*height:\s*4px;"), css);
        Assert.Matches(new Regex(@"margin:\s*0 -20px;\s*padding:\s*12px 20px calc\(26px"), css);
        Assert.Matches(new Regex(@"@media \(min-width: 1024px\)\s*\{\s*\.fmd-detail:has\(\.esv--booked\) > \.fmd-close\s*\{\s*display:\s*none;"), css);
        // The control: the ✕ is still drawn from 768 px for every other detail.
        Assert.Matches(new Regex(@"@media \(min-width: 768px\)\s*\{\s*\.fmd-close\s*\{\s*display:\s*flex;"), css);
    }

    // D52-E13 (#10650) — the sheet of a detail on the phone starts 96 px from the top of the screen (boards EventOwner & co, inset 96px 0 0), not at 34% of it; the strip above it follows the same edge.
    [Fact]
    public void PhoneSheet_StartsNinetySixPixelsFromTheTop_AndTheStripAboveItFollows()
    {
        var css = Read();

        Assert.Matches(new Regex(@"--fmd-sheet-top:\s*calc\(env\(safe-area-inset-top,\s*0px\)\s*\+\s*96px\);"), css);
        Assert.Matches(new Regex(@"\.fmd--sheet\.fmd-detail-open > \.fmd-detail\s*\{[^}]*top:\s*var\(--fmd-sheet-top\);"), css);
        Assert.Matches(new Regex(@"\.fmd--sheet\.fmd-detail-open > \.fmd-master\s*\{[^}]*flex:\s*0 0 var\(--fmd-sheet-top\);"), css);
        // The control: the old percentage is gone from both.
        Assert.DoesNotMatch(new Regex(@"\.fmd--sheet\.fmd-detail-open > \.fmd-(detail|master)\s*\{[^}]*(top:\s*34%|flex:\s*0 0 34%)"), css);
    }

    // D52-E13 regression (#10658): the sheet's top is where a page's pinned heads sit (`.me-space-head`, z-index 2, sticky), so it must stack ABOVE them — and still under the dock (29–31).
    [Fact]
    public void PhoneSheet_StacksAboveThePinnedHeads_AndBelowTheDock()
    {
        var sheet = Regex.Match(Read(), @"\.fmd--sheet\.fmd-detail-open > \.fmd-detail\s*\{[^}]*z-index:\s*(\d+);");
        Assert.True(sheet.Success);
        var sheetZ = int.Parse(sheet.Groups[1].Value);

        var feed = Read("Pages", "Student", "FeedPage.razor.css");
        var head = Regex.Match(feed, @"\.me-space-head\s*\{[^}]*z-index:\s*(\d+);");
        Assert.True(head.Success, "the control: the pinned head's z-index is read");
        Assert.True(sheetZ > int.Parse(head.Groups[1].Value), "the sheet must be drawn over the pinned head");
        Assert.True(sheetZ < 29, "the sheet must stay under the dock (29–31)");
    }

    private static string Read() => Read("Shared", "FlowMasterDetail.razor.css");

    private static string Read(params string[] under)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        var text = File.ReadAllText(WebSources.Resolve(Path.Combine([dir!, "src", "Web", "FlowOS.Web", "Components", .. under])));
        return Regex.Replace(text, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
    }
}
