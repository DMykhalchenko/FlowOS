// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Architecture.Web;

// P0 «Оболочка» (owner 2026-10-21/22, D13-L5, #7310): a detail panel and a tab strip have no colour of their own. The detail of a feed or a clients list (FlowMasterDetail — the wide pane and the narrow
// sheet) takes the sheet gradient of the page's bottom tone, so the dark theme follows the light one by construction; the strip is drawn on page tokens only. A literal colour, or a flat `--paper-2`,
// is how a panel came out as a foreign slab in dark. The calendar's own panel is held by CalendarDetailSurfaceGuardTests.
public sealed class DetailPanelSurfaceGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly Regex Background = new(@"background(?:-color)?\s*:\s*(?<value>[^;}]+)", RegexOptions.Compiled);

    private static readonly Regex ColourLiteral = new(@"#[0-9a-fA-F]{3,8}\b|\b(?:rgb|rgba|hsl|hsla)\(", RegexOptions.Compiled);

    // Comments name issues («#2959») and colours in prose; only declarations count.
    private static string Css(string file) =>
        Regex.Replace(File.ReadAllText(Path.Combine(RepoRoot, "src", "Web", "FlowOS.Web", "Components", "Shared", file)), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

    [Fact]
    public void TheMasterDetailPanel_TakesItsSurfaceFromTheSheetGradient_InEveryRuleThatPaintsIt()
    {
        var values = Background.Matches(Css("FlowMasterDetail.razor.css")).Select(m => m.Groups["value"].Value.Trim()).ToList();

        Assert.NotEmpty(values);   // the positive half: the panel IS painted somewhere in this file
        Assert.Contains("var(--sheet-grad)", values);
        Assert.DoesNotContain("var(--paper-2)", values);
    }

    [Theory]
    [InlineData("FlowMasterDetail.razor.css")]
    [InlineData("FlowRing.razor.css")]
    public void ThePanelAndTheStrip_PaintNoLiteralColour(string file)
    {
        var literals = Background.Matches(Css(file)).Select(m => m.Groups["value"].Value.Trim()).Where(v => ColourLiteral.IsMatch(v)).ToList();

        Assert.True(literals.Count == 0, $"{file} paints with a colour of its own — use the page / sheet tokens (D13-L5): {string.Join(" | ", literals)}");
    }

    [Fact]
    public void TheSheetTokens_AreDefinedInBothThemes()
    {
        var theme = File.ReadAllText(Path.Combine(RepoRoot, "src", "Web", "FlowOS.Web", "wwwroot", "css", "radzen-theme.css"));

        Assert.True(Regex.Matches(theme, @"--sheet-grad\s*:").Count >= 2);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
