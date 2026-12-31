// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-C10 (board DeskCalMonthDayPopover): «+N ще» in a month cell is a button that opens the day popover over the cell — the date, «· N заняття», ✕ and every class of the day as a row; Esc, ✕ or a click outside closes it. The
// popover is a grid item on the cell's own area, placed by data attributes (a CSP forbids an inline style), so the month does not reflow; from the 5th column it hangs from the right edge.
public sealed class FlowCalendarDayPopoverCssGuardTests
{
    [Fact]
    public void MoreIsAButton_ThatOpensThePopover_WithoutOpeningTheDayPanel()
    {
        var razor = Razor();

        Assert.Matches(@"<button type=""button"" class=""fcal-ev-more""[^>]*aria-haspopup=""dialog""[^>]*@onclick=""\(\) => OpenDayPopover\(c\.Date\)"" @onclick:stopPropagation=""true"" @onkeydown:stopPropagation=""true"">", razor);
        Assert.DoesNotContain("<span class=\"fcal-ev-more\">", razor);
        Assert.Contains("class=\"fcal-pop-anchor\" data-r=\"@(popIdx / 7 + 2)\" data-c=\"@(popIdx % 7 + 1)\"", razor);
        Assert.Contains("@onkeydown=\"OnPopKeyDown\"", razor);
        Assert.Contains("e.Key == \"Escape\"", razor);
        Assert.Contains("class=\"fcal-pop-scrim\" aria-hidden=\"true\" @onclick=\"CloseDayPopover\"", razor);
        Assert.Contains("class=\"fcal-pop-close\"", razor);
    }

    [Fact]
    public void ThePopover_IsAnchoredToTheCell_NoWiderThan320_ShiftedInwardAtTheEdge_WithTheElevationShadowToken()
    {
        var css = Css();
        var pop = Regex.Match(css, @"\.fcal-pop\s*\{([^}]*)\}").Groups[1].Value;

        Assert.Contains("position: absolute", pop);
        Assert.Contains("max-width: 320px", pop);
        Assert.Matches(@"width:\s*320px", pop);
        Assert.Contains("box-shadow: var(--shadow-xl)", pop);
        Assert.Matches(@"\.fcal-pop-anchor\[data-c=""5""\] \.fcal-pop,\s*\.fcal-pop-anchor\[data-c=""6""\] \.fcal-pop,\s*\.fcal-pop-anchor\[data-c=""7""\] \.fcal-pop\s*\{\s*left:\s*auto;\s*right:\s*0;", css);
        Assert.Matches(@"\.fcal-pop-anchor\[data-r=""7""\]\s*\{\s*grid-row:\s*7;", css);
        Assert.Matches(@"\.fcal-pop-anchor\[data-c=""7""\]\s*\{\s*grid-column:\s*7;", css);
        Assert.DoesNotContain("style=", Razor().Replace("style=\"fcal", string.Empty));   // no inline style anywhere in the popover (CSP)
    }

    private static string Css() => Regex.Replace(Read("FlowCalendar.razor.css"), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

    private static string Razor() => Read("FlowCalendar.razor");

    private static string Read(string file)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return File.ReadAllText(WebSources.Resolve(Path.Combine(dir!, "src", "Web", "FlowOS.Web", "Components", "Shared", file)));
    }
}
