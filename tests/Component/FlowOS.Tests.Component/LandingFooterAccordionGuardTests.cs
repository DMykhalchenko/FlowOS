using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #9105 — the phone footer's link groups are an accordion driven by a plain delegated script (`landing-footer.js`; the public pages are static SSR and the
// visitor may never get a circuit) and by CSS that reads `aria-expanded`. This pins both halves by shape; the click itself is driven in a browser (see the PR).
public sealed class LandingFooterAccordionGuardTests
{
    [Fact]
    public void TheScript_IsLoadedByTheAppShell_AndFlipsAriaExpandedOnTheToggle()
    {
        var app = File.ReadAllText(Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "App.razor"));
        Assert.Contains("js/landing-footer.js", app);

        var script = File.ReadAllText(Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "wwwroot", "js", "landing-footer.js"));
        Assert.Contains("[data-lp-footer-toggle]", script);
        Assert.Matches(new Regex(@"getAttribute\('aria-expanded'\) === 'true' \? 'false' : 'true'"), script);
        // From 768px the footer is a row, not an accordion: a click does nothing and the toggles leave the tab order.
        Assert.Contains("(min-width: 768px)", script);
        Assert.Contains("setAttribute('tabindex', '-1')", script);
    }

    [Fact]
    public void OnAPhone_ACollapsedGroupHidesItsPanel_AndTheWideLayoutNeverDoes()
    {
        var css = File.ReadAllText(WebSources.Resolve(Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Layout", "LandingLayout.razor.css")));

        var phone = Regex.Match(css, @"@media \(max-width: 767\.98px\) \{(?<body>[\s\S]*?)\n\}");
        Assert.True(phone.Success, "the phone media block of the footer accordion is missing");
        Assert.Matches(new Regex(@"\.lp-footer-toggle\[aria-expanded=""false""\] \+ \.lp-footer-panel \{ display: none; \}"), phone.Groups["body"].Value);

        // The hiding rule lives only inside the phone block: outside it no rule may hide a panel.
        Assert.DoesNotMatch(new Regex(@"\.lp-footer-panel \{ display: none"), css.Replace(phone.Value, string.Empty));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
