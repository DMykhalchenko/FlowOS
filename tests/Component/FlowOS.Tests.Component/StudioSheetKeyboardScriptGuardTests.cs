using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #8440 — the phone sheets over /s/{Slug} are a place in the URL and work before any circuit, so their keyboard
// behaviour lives in the plain delegated script, not in a component. This pins its three halves by shape (the
// behaviour itself is driven with real key events in a browser, see the PR): Esc closes, Tab is kept inside the
// open sheet, and focus is asked for again until the still-hidden layer can take it.
public sealed class StudioSheetKeyboardScriptGuardTests
{
    private static string Script => File.ReadAllText(Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web", "wwwroot", "js", "studio-sheets.js"));

    [Fact]
    public void Escape_ClosesTheOpenSheet()
    {
        Assert.Matches(new Regex(@"e\.key === 'Escape'[^\n]*close\(\)"), Script);
    }

    [Fact]
    public void Tab_IsWrappedInsideTheOpenSheet_BothDirections()
    {
        var script = Script;

        Assert.Contains("e.key !== 'Tab'", script);
        Assert.Matches(new Regex(@"e\.shiftKey && active === first[\s\S]{0,80}last\.focus"), script);
        Assert.Matches(new Regex(@"!e\.shiftKey && active === last[\s\S]{0,80}first\.focus"), script);
        // A Tab that starts outside the sheet (the scrim link, the page behind) is pulled back in.
        Assert.Matches(new Regex(@"!sheet\.contains\(active\)"), script);
    }

    [Fact]
    public void Opening_AsksForFocusAgain_BecauseTheClosedLayerIsHidden()
    {
        var script = Script;

        Assert.Contains("function focusSheet(", script);
        Assert.Contains("requestAnimationFrame", script);
        Assert.Matches(new Regex(@"focusSheet\(now\.querySelector\('\.shs'\)"), script);
    }

    [Fact]
    public void ClosingReturnsFocusToTheOpener()
    {
        Assert.Matches(new Regex(@"opener\.focus\(\{ preventScroll: true \}\)"), Script);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
