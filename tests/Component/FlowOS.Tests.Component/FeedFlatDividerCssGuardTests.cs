// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #8766 (audit-item-styles T3, boards Actual / DeskActual / Payments / Statuses) — the feed draws ONE line per row and a
// day header with its own line, nothing else.
//
// Before: three layers stacked under a row (`.fd-item::after`, `.fc-card::after`, a hover highlight), a day header
// that was a lowercase 12px label with no line, a depth ladder (`fd-depth`) that faded rows by scroll position, a
// mask on the list and a gap between rows. The rule it replaces — a class row drawing its own line while the feed
// drew a second one under it (owner, 2026-10-21) — is the same defect one layer up: any line the list adds on top of
// the row's own is a second line.
//
// These are CSS-source guards: the visual claim is measured live at 390 and 1440 px, and nothing in a component test can
// re-run a scroll-timeline, so a source guard is what stops the retired rules coming back.
public sealed class FeedFlatDividerCssGuardTests
{
    [Fact]
    public void TheFeedAddsNoLineOfItsOwnUnderARow_TheRowHasItsLine()
    {
        var feed = ReadCss("src", "Web", "FlowOS.Web", "Components", "Pages", "Student", "FeedPage.razor.css");
        var card = ReadCss("src", "Web", "FlowOS.Web", "Components", "Shared", "FlowCard.razor.css");
        var row = ReadCss("src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowClassRow.razor.css");

        // The positive halves, in the same test (verify gate 3): the rows' own lines must be found by the same kind of
        // pattern, or "the feed draws none" is passing because the instrument found nothing.
        Assert.Matches(@"\.cr\s*\{[^}]*border-bottom:\s*1px solid", row);
        Assert.Matches(@"\.fc-card\s*\{[^}]*border-bottom:\s*1px solid var\(--line-row\)", card);

        Assert.DoesNotContain(".fd-item::after", feed);
        // #11170 — the feed has exactly ONE pseudo-element rule, `.fd::after`: the invisible end spacer that lets the last row scroll clear of the dock. It paints nothing; any other one, or one that draws, is a line of the
        // feed's own.
        var afterRules = Regex.Matches(feed, @"(?<sel>[\w.\-:>\s]*)::after\s*\{(?<body>[^}]*)\}").ToList();
        Assert.Single(afterRules);
        Assert.Equal(".fd", afterRules[0].Groups["sel"].Value.Trim());
        Assert.DoesNotMatch(@"border|background|box-shadow|outline", afterRules[0].Groups["body"].Value);
        Assert.DoesNotMatch(@"\.fd\s+::deep\s+\.fc-card\s*\{[^}]*border-bottom:\s*0", feed);
    }

    [Fact]
    public void DayHeader_IsTheBoardsHeader_WordLeftDateRightAndALineAtPoint45()
    {
        var css = ReadCss("src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowDayHead.razor.css");

        var header = Rule(css, @"\.fd-day\s*\{");
        Assert.Contains("justify-content: space-between", header);
        Assert.Matches(@"border-bottom:\s*1px solid color-mix\(in srgb, var\(--sumi\) 45%", header);
        Assert.DoesNotContain("text-transform", header);

        Assert.Matches(@"font:\s*700 13px", Rule(css, @"\.fd-day-word\s*\{"));
        Assert.Matches(@"font:\s*400 12px", Rule(css, @"\.fd-day-date\s*\{"));
    }

    [Fact]
    public void TheList_HasNoDepthLadder_NoMask_AndNoGapBetweenRows()
    {
        var css = ReadCss("src", "Web", "FlowOS.Web", "Components", "Pages", "Student", "FeedPage.razor.css");
        var list = Rule(css, @"\n\.fd\s*\{");

        Assert.DoesNotContain("fd-depth", css);
        Assert.DoesNotContain("view-timeline", css);
        Assert.DoesNotContain("animation", Rule(css, @"\.fd-item\s*\{"));
        Assert.DoesNotContain("animation", Rule(ReadCss("src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowDayHead.razor.css"), @"\.fd-day\s*\{"));
        Assert.DoesNotContain("mask", list);
        Assert.DoesNotContain("gap", list);
    }

    private static string Rule(string css, string selectorPattern)
    {
        var m = Regex.Match(css, selectorPattern + @"(?<body>[^}]*)\}");
        Assert.True(m.Success, $"CSS rule '{selectorPattern}' not found");
        return m.Groups["body"].Value;
    }

    private static string ReadCss(params string[] path)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        // These guards assert on DECLARATIONS; the comments legitimately describe what was removed.
        return Regex.Replace(File.ReadAllText(Path.Combine([dir!, .. path])), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
    }
}
