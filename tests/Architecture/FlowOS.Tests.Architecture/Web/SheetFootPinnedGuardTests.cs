// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// #13057 — from 1024px a FlowSheet is a side panel and a scroller, not a flex column, so the foot of its keys (FlowPanelActions) stood right under the content. The panel rule makes a panel that
// brings a plain foot a column and pins the foot to its bottom edge; this holds the rule, not the pixels (the pixels are measured live, boards DeskMySeekRequests / ActionBarDeskActual).
public sealed class SheetFootPinnedGuardTests
{
    private static readonly string Css = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowSheetPanel.razor.css"));

    private static string FootBlock()
    {
        var start = Css.IndexOf("#13057", StringComparison.Ordinal);
        Assert.True(start >= 0, "the foot rule of the side panel is not in FlowSheetPanel.razor.css");
        return Css[start..];
    }

    [Fact]
    public void ASidePanelThatBringsAPlainFoot_IsAColumn()
    {
        Assert.Matches(@"\.fsh-sheet[^{]*:has\(> \.fpa:not\(\[class\*=""fpa--""\]\)\)\s*\{\s*display:\s*flex;\s*flex-direction:\s*column;", FootBlock());
    }

    [Fact]
    public void TheContentOfTheColumn_IsReachedThroughDeep_BecauseItIsAnotherComponentsMarkup()
    {
        Assert.Matches(@"> ::deep :not\(\.fpa\)\s*\{\s*flex:\s*none;", FootBlock());
    }

    [Fact]
    public void ThePlainFoot_IsPinnedToTheBottomEdge_AndRunsAcrossThePanel()
    {
        var rule = Regex.Match(FootBlock(), @"> ::deep \.fpa:not\(\[class\*=""fpa--""\]\)\s*\{(?<body>[^}]*)\}");

        Assert.True(rule.Success);
        Assert.Contains("position: sticky;", rule.Groups["body"].Value, StringComparison.Ordinal);
        Assert.Contains("bottom: 0;", rule.Groups["body"].Value, StringComparison.Ordinal);
        Assert.Contains("margin: auto -28px 0;", rule.Groups["body"].Value, StringComparison.Ordinal);
    }

    [Fact]
    public void TheRule_StandsInTheDesktopWidth_SoAPhoneSheetKeepsItsDock()
    {
        var at = Css.IndexOf("#13057", StringComparison.Ordinal);
        var media = Css.IndexOf("@media", at, StringComparison.Ordinal);

        Assert.StartsWith("@media (min-width: 1024px)", Css[media..], StringComparison.Ordinal);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("tests.repo_root_not_found");
    }
}
