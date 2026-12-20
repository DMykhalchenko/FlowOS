// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// #13061 — from 1024px the keys of a step panel are the panel's plain foot (a hairline, edge to edge), not a framed plate inset from the edges. This holds the rules; the pixels are measured live.
public sealed class PanelStepFootGuardTests
{
    [Theory]
    [InlineData("Shared/PanelStepChrome.razor.css", ".psc-foot")]
    [InlineData("Pages/Practitioner/HallRulesSheet.razor.css", ".hrs-foot")]
    public void TheDesktopFoot_IsAHairlineRowOnThePanelsBottomEdge_NotAPlate(string file, string selector)
    {
        var css = Read(file);
        var desk = css[css.IndexOf("@media (min-width: 1024px)", StringComparison.Ordinal)..];
        var rule = Regex.Match(desk, @"(?m)^\s*" + Regex.Escape(selector) + @"\s*\{(?<body>[^}]*)\}").Groups["body"].Value;

        Assert.Contains("bottom: 0;", rule, StringComparison.Ordinal);
        Assert.Contains("margin: auto -28px 0;", rule, StringComparison.Ordinal);
        Assert.Contains("border-top: 1px solid var(--line-row);", rule, StringComparison.Ordinal);
        Assert.DoesNotContain("border-radius", rule, StringComparison.Ordinal);
    }

    [Fact]
    public void TheMapStepOfTheClassPlacePane_PutsTheFootOnThePanesBottomEdge()
    {
        Assert.Matches(@"\.cps--step ::deep \.psc-foot \{ position: absolute; left: 0; right: 0; bottom: 0; margin: 0; \}", Read("Shared/ClassPlaceDetail.razor.css"));
    }

    private static string Read(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        var root = dir?.FullName ?? throw new InvalidOperationException("tests.repo_root_not_found");
        return File.ReadAllText(WebSources.Resolve(Path.Combine(root, "src", "Web", "FlowOS.Web", "Components", file)));
    }
}
