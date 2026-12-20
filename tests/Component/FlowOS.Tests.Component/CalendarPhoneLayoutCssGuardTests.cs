// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Component;

// D13-S2 (owner 2026-10-22, #8293): the phone calendar's layout is derived from the screen, not fitted to the board's 844 px. A component test cannot lay a page out, so what it can hold is the STYLE:
// the numbers that were fitted are gone and the rules that replace them are there. The measured half is a probe in a browser (.claude/skills/verify/scripts/probe-8293-calendar-phone-layout.js), run at
// 360x800, 390x844 and 430x932 — it is what says the button is above the dock and the tab's border is centred on its label.
public sealed partial class CalendarPhoneLayoutCssGuardTests
{
    [GeneratedRegex(@"\.fcal-pstate(?:--day|\.fcal-pstate--week)\b[^{]*\{[^}]*(?:padding-top|margin-top)\s*:\s*\d+px", RegexOptions.Singleline)]
    private static partial Regex EmptyStateOffsetInPx();

    [GeneratedRegex(@"\.fcal-shell--phone \.fcal-pstate--day,\s*\.fcal-shell--phone \.fcal-pstate\.fcal-pstate--week\s*\{[^}]*flex:\s*1 1 auto[^}]*justify-content:\s*center", RegexOptions.Singleline)]
    private static partial Regex EmptyStateCentredInTheListArea();

    [GeneratedRegex(@"\.fcal-shell--phone \.fcal-toolbar ::deep \.seg-item\.seg-on\s*\{[^}]*border-bottom:\s*2px solid var\(--take\)", RegexOptions.Singleline)]
    private static partial Regex ActiveTabCarriesItsOwnBorder();

    [GeneratedRegex(@"\.fcal-shell--phone \.fcal-toolbar ::deep \.seg-line[^{]*\{[^}]*display:\s*none", RegexOptions.Singleline)]
    private static partial Regex SlidingLineIsOffOnThePhone();

    [GeneratedRegex(@"\.fcal-shell--phone \.fcal-pin\s*\{[^}]*background:\s*var\(--paper\) var\(--bg-grad\) fixed", RegexOptions.Singleline)]
    private static partial Regex PinnedUnitIsOnThePageGradient();

    // Owner 17.11 (#10672, board CalendarMonth): choosing a date mutes nothing — the grid never recedes (opacity) while the day's panel is open.
    [Fact]
    public void ChoosingADate_DoesNotDimTheMonthGrid()
    {
        var css = Calendar();

        Assert.DoesNotMatch(new Regex(@"\.fcal-shell--has-panel[^{]*\.fcal-grid\s*\{[^}]*opacity", RegexOptions.Singleline), css);
        // The positive half: the selected day is still the filled ink circle (the phone's «pick» state), so the rule above is not absent for lack of a selected style.
        Assert.Matches(new Regex(@"\.fcal-shell--phone \.fcal-cell--pick \.fcal-cell-num\s*\{[^}]*background:\s*var\(--sumi\)", RegexOptions.Singleline), css);
    }

    [Fact]
    public void TheEmptyDayAndWeek_AreNotPlacedByANumberFittedToAScreen()
    {
        var css = Calendar();

        Assert.Matches(EmptyStateCentredInTheListArea(), css);   // the positive half: what places them instead
        Assert.DoesNotMatch(EmptyStateOffsetInPx(), css);
    }

    [Fact]
    public void ThePhoneShell_IsAFlexColumnChain_AtLeastAsTallAsItsContainer_AndGrowsWithItsContent()
    {
        Assert.Matches(@"\.fcal-shell--phone\s*\{[^}]*display:\s*flex[^}]*flex-direction:\s*column[^}]*min-height:\s*0[^}]*flex:\s*1 0 auto", Calendar());
        var app = File.ReadAllText(WebSources.Resolve(Path.Combine(Web(), "..", "FlowOS.Web.UI", "wwwroot", "css", "app.css")));
        Assert.Matches(@"\.flow-content > \.cal-shell:has\(\.fcal-shell--phone\)\s*\{[^}]*display:\s*flex[^}]*height:\s*auto[^}]*min-height:\s*100%", app);
        Assert.Matches(@"\.fmd-master\s*\{[^}]*flex:\s*1 0 auto", app);   // no link of the chain is a fixed `height: 100%` that lets the content overflow past the page's reserve
    }

    [Fact]
    // D52-K10 (owner 06.11) cancels the underlined tab of C6: the phone segment is FlowSegmented's K7 switch — a recessed track and a raised pill — and the calendar draws no underline of its own.
    public void TheSegment_IsTheK7Switch_NotAnUnderlinedTab()
    {
        Assert.DoesNotMatch(ActiveTabCarriesItsOwnBorder(), Calendar());
        Assert.DoesNotMatch(SlidingLineIsOffOnThePhone(), Calendar());
        var seg = File.ReadAllText(WebSources.Resolve(Path.Combine(Web(), "Components", "Shared", "FlowSegmented.razor.css")));
        Assert.Matches(@"\.seg:not\(\.seg-filled\):not\(\.seg-tabs\)\s*\{[^}]*box-shadow:\s*var\(--key-press\)", seg);
        Assert.Matches(@"\.seg-pill\s*\{[^}]*box-shadow:\s*var\(--key-raise\)", seg);
    }

    [Fact]
    // D52-K10b (owner 06.11): the axis of a head with action keys is the centre of the KEY — the label hangs from the key, out of the cell's height. A component test cannot lay a head out; the measured half is a
    // probe at 1440 and 1850 (the key's centre = the title's, ‹ ›, «Сьогодні» and the switch, ±1px).
    public void TheHeadActionLabel_HangsFromTheKey_NotInTheCellHeight()
    {
        var fha = File.ReadAllText(WebSources.Resolve(Path.Combine(Web(), "Components", "Shared", "FlowHeadActions.razor.css")));
        Assert.Matches(@"\.fha-cell\s*\{[^}]*height:\s*var\(--key-size-action\)", fha);
        Assert.Matches(@"\.fha-label\s*\{[^}]*position:\s*absolute[^}]*top:\s*calc\(100% \+ 5px\)", fha);
    }

    [Fact]
    // D52-K10c (owner 06.11): «Сьогодні» is a raised pill 40 beside ‹ ›, the keys' face and shadow, no outline.
    public void Today_IsARaisedPill()
    {
        Assert.Matches(@"\.fcal-today\s*\{[^}]*min-height:\s*40px[^}]*border:\s*0[^}]*background:\s*var\(--key-face-fill\)[^}]*box-shadow:\s*var\(--key-raise\)", Calendar());
    }

    [Fact]
    public void ThePinnedUnit_IsOnThePageGradient_SoNoStripShowsBehindTheGridAndTheList()
    {
        Assert.Matches(PinnedUnitIsOnThePageGradient(), Calendar());
    }

    [Fact]
    // #10095 (board CalendarMonthCompact): the month grid is padded 10 from the SCREEN edge — the page keeps 16, so the grid takes 16 back and pads 10 (the old `padding: 0 16px` made 32) — and the legend adds no
    // gutter of its own (x = 16 .. 374). The month's day row is 18/600 · 15/700 · 14/700; the week stays on Calendar.
    public void ThePhoneMonth_GridIsPadded10_LegendHasNoGutter_DayRowIsTheCompactBoards()
    {
        var css = Calendar();

        Assert.Matches(@"\.fcal-shell--phone \.fcal-grid\s*\{[^}]*margin-inline:\s*-16px[^}]*padding:\s*0 10px", css);
        Assert.Matches(@"\.fcal-shell--phone \.fcal-plegend\s*\{[^}]*padding:\s*6px 0 0", css);
        Assert.Matches(@"\.fcal-shell--phone \.fcal-bydays ::deep \.cr-t\s*\{[^}]*font-size:\s*18px", css);
        Assert.Matches(@"\.fcal-shell--phone \.fcal-bydays ::deep \.cr-n\s*\{[^}]*font-weight:\s*700", css);
        Assert.Matches(@"\.fcal-shell--phone \.fcal-bydays ::deep \.cr-s\s*\{[^}]*font-weight:\s*700", css);
    }

    [Fact]
    // #10095 (owner 11.11): from 1024 the calendar title is Cormorant 32 (D52-K8, DeskCalendarHead) and the desktop weekday row is written as «пн вт…», not upper-cased (DeskCalMonth).
    public void TheDesktopHead_TitleIs32From1024_AndTheWeekdayRowIsNotUpperCased()
    {
        var css = Calendar();

        Assert.Matches(@"@media \(min-width: 1024px\)\s*\{[^@]*\.fcal-title\s*\{[^}]*font-size:\s*32px", css);
        Assert.Matches(@"\.fcal-shell--month \.fcal-day-hdr\s*\{[^}]*text-transform:\s*none", css);
    }

    [Fact]
    // #10095 (owner 11.11, D52-K4a): with the rail the calendar's head and its filter row stand on the column's x = 140 (the plate's right edge + 36) — the shell, the head and the filter row add no side gutter of their own.
    public void TheRailCalendar_HeadAndFilterRow_AddNoGutterOfTheirOwn()
    {
        var css = Calendar();
        Assert.Matches(@"\.flow-shell--rail \.fcal-header\s*\{[^}]*padding-inline:\s*0", css);
        Assert.Matches(@"\.flow-shell--rail \.fcal-filter-row ::deep \.ff-row\s*\{[^}]*padding-inline:\s*0", css);
        var layout = File.ReadAllText(WebSources.Resolve(Path.Combine(Web(), "Components", "Layout", "MainLayout.razor.css")));
        Assert.Matches(@"\.flow-shell--rail ::deep \.cal-shell\s*\{[^}]*padding-inline:\s*0", layout);
    }

    [Fact]
    public void TheGuards_CanSayNo()
    {
        Assert.Matches(EmptyStateOffsetInPx(), ".fcal-shell--phone .fcal-pstate--day { padding-top: 150px; text-align: center; }");
        Assert.Matches(EmptyStateOffsetInPx(), ".fcal-shell--phone .fcal-pstate.fcal-pstate--week { padding-top: 220px; }");
        Assert.DoesNotMatch(ActiveTabCarriesItsOwnBorder(), ".fcal-shell--phone .fcal-toolbar ::deep .seg-item.seg-on { color: var(--take-ink); }");
        Assert.Matches(ActiveTabCarriesItsOwnBorder(), ".fcal-shell--phone .fcal-toolbar ::deep .seg-item.seg-on { border-bottom: 2px solid var(--take); }");
        Assert.DoesNotMatch(PinnedUnitIsOnThePageGradient(), ".fcal-shell--phone .fcal-pin { background: color-mix(in srgb, var(--paper) 94%, transparent); }");
    }

    private static string Calendar() => File.ReadAllText(WebSources.Resolve(Path.Combine(Web(), "Components", "Shared", "FlowCalendar.razor.css")));

    private static string Web()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return Path.Combine(dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly."), "src", "Web", "FlowOS.Web");
    }
}
