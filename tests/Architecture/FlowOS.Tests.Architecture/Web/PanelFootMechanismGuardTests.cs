// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #9483 (owner 04.11): the foot of a panel — the round keys of FlowPanelActions — is ONE mechanism, and the way it tore was always the same: a detail whose root scrolled on its own put the
/// foot under that scroller, mid-panel, over the fields, on a tinted plate («гудзики на підносі»). The invariants are in the two stylesheets, so they are pinned there:
/// the pane that carries a foot does not scroll itself, its body is the ONE scroller, and the foot is the pane's last row outside it, on the pane's own ground — no fill, no blur, no radius, not sticky
/// (nothing scrolls under it, so nothing has to be hidden by it).
/// </summary>
public sealed class PanelFootMechanismGuardTests
{
    private static readonly string Shared = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Shared");

    [Fact]
    public void TheFoot_HasNoGroundOfItsOwn_AndIsNotSticky()
    {
        var css = StripComments(File.ReadAllText(Path.Combine(Shared, "FlowPanelActions.razor.css")));
        var rule = AllRules(css, @"\.fpa");

        foreach (var forbidden in new[] { "background", "backdrop-filter", "border-radius", "position: sticky", "position:sticky" })
            Assert.DoesNotContain(forbidden, rule);

        Assert.Contains("border-top", rule);
    }

    [Fact]
    public void ThePaneThatCarriesAFoot_DoesNotScroll_ItsBodyIsTheOneScroller()
    {
        var css = StripComments(File.ReadAllText(Path.Combine(Shared, "FlowMasterDetail.razor.css")));

        var pane = Rule(css, @"\.fmd-detail:has\(> \.fpa\)");
        Assert.Contains("overflow: hidden", pane);

        var body = Rule(css, @"\.fmd-detail:has\(> \.fpa\) > \.fmd-detail-body");
        Assert.Contains("overflow-y: auto", body);
        Assert.Contains("min-height: 0", body);

        // A detail root does not scroll on its own inside the pane.
        var roots = Rule(css, @"\.fmd-detail:has\(> \.fpa\) > \.fmd-detail-body ::deep > \*");
        Assert.Contains("overflow-y: visible", roots);
        Assert.Contains("max-height: none", roots);
    }

    [Fact]
    public void FlowMasterDetail_PutsTheDetailInItsOwnBody_AndTheFootOutsideIt()
    {
        var razor = File.ReadAllText(Path.Combine(Shared, "FlowMasterDetail.razor"));

        var body = razor.IndexOf("<div class=\"fmd-detail-body\">@Detail</div>", StringComparison.Ordinal);
        var foot = razor.IndexOf("<FlowPanelActions />", StringComparison.Ordinal);
        Assert.True(body >= 0, "the detail must be rendered inside .fmd-detail-body");
        Assert.True(foot > body, "the foot must come after the body, outside it");
    }

    private static string Rule(string css, string selectorPattern)
    {
        var m = Regex.Match(css, @"(?<![\w.\-\]>])" + selectorPattern + @"\s*\{(?<body>[^}]*)\}");
        Assert.True(m.Success, $"CSS rule '{selectorPattern}' not found");
        return m.Groups["body"].Value;
    }

    // `.fpa` is declared more than once (the phone's display:none, the wide display:block, the foot itself) — every declaration counts.
    private static string AllRules(string css, string selectorPattern) =>
        string.Join('\n', Regex.Matches(css, @"(?<![\w.\-\]>])" + selectorPattern + @"\s*\{(?<body>[^}]*)\}").Select(m => m.Groups["body"].Value));

    private static string StripComments(string css) => Regex.Replace(css, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

    private static string FindRepoRoot()
    {
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
