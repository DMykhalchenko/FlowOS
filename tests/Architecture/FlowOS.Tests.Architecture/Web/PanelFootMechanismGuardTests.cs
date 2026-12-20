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
        var css = StripComments(File.ReadAllText(WebSources.Resolve(Path.Combine(Shared, "FlowPanelActions.razor.css"))));
        var rule = AllRules(css, @"\.fpa");

        foreach (var forbidden in new[] { "background", "backdrop-filter", "border-radius", "position: sticky", "position:sticky" })
            Assert.DoesNotContain(forbidden, rule);

        Assert.Contains("border-top", rule);
    }

    [Fact]
    public void ThePaneThatCarriesAFoot_DoesNotScroll_ItsBodyIsTheOneScroller()
    {
        var css = StripComments(File.ReadAllText(WebSources.Resolve(Path.Combine(Shared, "FlowMasterDetail.razor.css"))));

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
        var razor = File.ReadAllText(WebSources.Resolve(Path.Combine(Shared, "FlowMasterDetail.razor")));

        var body = razor.IndexOf("<div class=\"fmd-detail-body\">@Detail</div>", StringComparison.Ordinal);
        var foot = razor.IndexOf("<FlowPanelActions />", StringComparison.Ordinal);
        Assert.True(body >= 0, "the detail must be rendered inside .fmd-detail-body");
        Assert.True(foot > body, "the foot must come after the body, outside it");
    }

    // #9483, the phone: a detail sheet that can be dismissed without the dock (`fmd--foot` = Sheet + OnDismiss) carries the keys as ITS OWN foot, with one scroller above it, and the app dock is not drawn under it.
    [Fact]
    public void ADismissibleDetailSheet_CarriesItsOwnFoot_AndCoversTheDock()
    {
        const string Foot = ".fpa:not([class*=\"fpa--\"])";
        var css = StripComments(File.ReadAllText(WebSources.Resolve(Path.Combine(Shared, "FlowMasterDetail.razor.css"))));
        var phone = css[css.IndexOf("@media (max-width: 767px) {\n    .fmd--foot", StringComparison.Ordinal)..];

        Assert.Contains($".fmd--foot.fmd-detail-open > .fmd-detail ::deep > {Foot}", phone);

        var pane = $".fmd--foot.fmd-detail-open > .fmd-detail:has(> {Foot})";
        Assert.Contains("overflow: hidden", Rule(phone, Regex.Escape(pane)));
        Assert.Contains("overflow-y: auto", Rule(phone, Regex.Escape(pane + " > .fmd-detail-body")));

        var razor = File.ReadAllText(WebSources.Resolve(Path.Combine(Shared, "FlowMasterDetail.razor")));
        Assert.Contains("Sheet && OnDismiss.HasDelegate ? \"fmd--foot\"", razor);

        var app = StripComments(File.ReadAllText(WebSources.Resolve(Path.Combine(Shared, "..", "..", "..", "FlowOS.Web.UI", "wwwroot", "css", "app.css"))));
        // #12492 — and the dock comes back while a sheet is open over the panel: the keys it then carries are the sheet's, the panel's foot is under the scrim.
        Assert.Contains($"body:not(:has(.fsh-scrim)):has(.fmd--foot.fmd-detail-open > .fmd-detail > {Foot}) :is(.dock-wrap, .dock-fade)", app);
    }

    // #9483, the one-scroller invariant for the DETAIL a pane hosts: a component rendered in a <Detail> slot may not carry a body that scrolls on its own (`overflow-y: auto|scroll` with no `max-height`) unless
    // FlowMasterDetail.razor.css turns it off inside the pane — otherwise the pane has two scrollers and the foot tears again. A bounded list (`max-height`) is a widget, not the body.
    [Fact]
    public void ADetailComponent_HasNoBodyScrollerOfItsOwn_ThatThePaneDoesNotSwitchOff()
    {
        var components = Path.Combine(Shared, "..");
        var mdCss = StripComments(File.ReadAllText(WebSources.Resolve(Path.Combine(Shared, "FlowMasterDetail.razor.css"))));
        var hosted = WebSources.Enumerate(components, "*.razor", SearchOption.AllDirectories)
            .SelectMany(f => Regex.Matches(File.ReadAllText(WebSources.Resolve(f)), @"<Detail>(?<body>.*?)</Detail>", RegexOptions.Singleline).Select(m => m.Groups["body"].Value))
            .SelectMany(body => Regex.Matches(body, @"<(?<name>[A-Z]\w+)").Select(m => m.Groups["name"].Value))
            .ToHashSet();

        var offenders = new List<string>();
        var found = 0;
        foreach (var name in hosted)
        {
            var file = Directory.EnumerateFiles(components, name + ".razor.css", SearchOption.AllDirectories).FirstOrDefault();
            if (file is null)
                continue;

            foreach (Match rule in Regex.Matches(StripComments(File.ReadAllText(WebSources.Resolve(file))), @"(?<sel>[^{}]+)\{(?<body>[^}]*)\}"))
            {
                var body = rule.Groups["body"].Value;
                if (!Regex.IsMatch(body, @"overflow(-y)?\s*:\s*(auto|scroll)\b") || body.Contains("max-height"))
                    continue;

                found++;
                foreach (Match cls in Regex.Matches(rule.Groups["sel"].Value, @"\.(?<c>[\w-]+)"))
                    if (!Regex.IsMatch(mdCss, @"::deep :is\([^)]*\." + Regex.Escape(cls.Groups["c"].Value) + @"\b[^)]*\)\s*\{[^}]*overflow:\s*visible"))
                        offenders.Add($"{name}: .{cls.Groups["c"].Value}");
            }
        }

        // The positive half: the scan must actually have met the scrollers it exists to catch, or an empty offender list proves nothing.
        Assert.True(found >= 3, "the scan found no body scrollers at all — the Detail-slot or stylesheet lookup stopped matching");
        Assert.True(offenders.Count == 0, "A component hosted in a <Detail> slot scrolls its body on its own; add it to the `::deep :is(...)` rule in FlowMasterDetail.razor.css or bound it: " + string.Join(", ", offenders));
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
