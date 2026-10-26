using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #7688 layer 3/4 — the public bar's phone menu is a plain delegated script (`landing-menu.js`), because the public pages are static SSR and the
// visitor may never get a circuit. This pins its halves by shape; the behaviour itself — a real click on ☰, Tab and Shift+Tab cycling, Escape,
// the scrim, a swipe down, a tap on an item — is driven in a browser (see the PR). Pinned so a refactor cannot drop one silently.
public sealed class LandingMenuScriptGuardTests
{
    private static string Script => File.ReadAllText(Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web", "wwwroot", "js", "landing-menu.js"));

    [Fact]
    public void TheScript_IsLoadedByTheAppShell_AndNamesTheMarkupItDrives()
    {
        var app = File.ReadAllText(Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "App.razor"));
        Assert.Contains("js/landing-menu.js", app);

        var script = Script;
        Assert.Contains("[data-lp-menu]", script);
        Assert.Contains("[data-lp-menu-toggle]", script);
        Assert.Contains("[data-lp-menu-close]", script);
    }

    [Fact]
    public void Escape_ClosesTheMenu_AndGivesFocusBackToTheButton()
    {
        Assert.Matches(new Regex(@"e\.key === 'Escape'[^\n]*close\(true\)"), Script);
        Assert.Matches(new Regex(@"t\.focus\(\{ preventScroll: true \}\)"), Script);
    }

    [Fact]
    public void Tab_IsWrappedInsideTheBarButtonAndTheSheet_BothDirections()
    {
        var script = Script;

        Assert.Contains("e.key !== 'Tab'", script);
        Assert.Matches(new Regex(@"e\.shiftKey && \(active === first \|\| active === sheet\)[\s\S]{0,80}last\.focus"), script);
        Assert.Matches(new Regex(@"!e\.shiftKey && active === last[\s\S]{0,80}first\.focus"), script);
        // A Tab that starts outside the bar button and the sheet (the page behind) is pulled back in.
        Assert.Matches(new Regex(@"!sheet\.contains\(active\)"), script);
        // The ☰/✕ button is the first stop, so the cycle goes bar button → sheet → bar button.
        Assert.Matches(new Regex(@"\[t\]\.concat\(inSheet\)"), script);
    }

    [Fact]
    public void ASwipeDownOnTheSheet_Closes_OnlyWhenItStartsAtTheTop()
    {
        var script = Script;

        Assert.Contains("CLOSE_SWIPE = 60", script);
        Assert.Matches(new Regex(@"sheet\.scrollTop === 0"), script);
        Assert.Matches(new Regex(@"dy > CLOSE_SWIPE\) close\(true\)"), script);
    }

    [Fact]
    public void Opening_UnlocksTheSheet_AsksForFocusAgain_AndLocksThePage()
    {
        var script = Script;

        Assert.Contains("l.removeAttribute('inert')", script);
        Assert.Contains("function focusSheet(", script);
        Assert.Contains("requestAnimationFrame", script);
        Assert.Contains("lp-menu-open", script);
        // Closing puts `inert` back, so a closed sheet takes no focus and no click.
        Assert.Contains("l.setAttribute('inert', '')", script);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
