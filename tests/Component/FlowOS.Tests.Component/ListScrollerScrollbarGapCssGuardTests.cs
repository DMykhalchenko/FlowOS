// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #12979 — the scroller of a list page (.flow-list-scroll, app.css) keeps a gap between its rows and a classic scrollbar. bUnit has no layout engine, so this asserts the
// committed CSS: the gap is declared from 768 px, comes after the base rule, and the base rule itself stays free of it (a phone keeps the full width).
public sealed class ListScrollerScrollbarGapCssGuardTests
{
    [Fact]
    public void From768px_TheScrollerKeepsAGapOnTheSideOfTheBar()
    {
        var css = ReadCss();

        Assert.Matches(@"@media \(min-width: 768px\) \{\s*\.flow-list-scroll \{[^}]*padding-inline-end:\s*var\(--space-4\)", css);
    }

    [Fact]
    public void TheBaseRule_DoesNotNarrowTheScroller_AndTheGapRuleComesAfterIt()
    {
        var css = ReadCss();
        var baseRule = Regex.Match(css, @"(?m)^\.flow-list-scroll \{(?<body>[^}]*)\}");

        Assert.True(baseRule.Success);
        Assert.DoesNotContain("padding-inline-end", baseRule.Groups["body"].Value);
        Assert.DoesNotContain("padding-right", baseRule.Groups["body"].Value);
        Assert.True(css.IndexOf("#12979", StringComparison.Ordinal) > baseRule.Index, "the gap rule must follow the base .flow-list-scroll rule.");
    }

    private static string ReadCss()
    {
        var current = AppContext.BaseDirectory;
        while (current is not null && !File.Exists(Path.Combine(current, "FlowOS.sln")))
            current = Path.GetDirectoryName(current);

        Assert.NotNull(current);
        return File.ReadAllText(Path.Combine(current, "src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "app.css")).ReplaceLineEndings("\n");
    }
}
