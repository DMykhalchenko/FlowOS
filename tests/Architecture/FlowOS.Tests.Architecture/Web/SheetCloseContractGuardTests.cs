using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #6831 — component-canon §4d: every sheet closes by swipe-down and a tap outside it (Escape too), with no dock
/// «Закрити» key, and none of them carries a ×. Each sheet had hand-wired its own `close` glyph
/// button before this; the rule is structural because the habit is — a new picker copied from the old one
/// would bring the × back.
///
/// A `FlowSheet` is the one mechanism, so the guard scans what a caller puts INSIDE it: a `close` icon, a
/// literal ×, or a `*-close` class there is a second exit the contract forbids. A × that removes a row item or
/// clears a query sits outside a sheet and is not matched.
/// </summary>
public sealed class SheetCloseContractGuardTests
{
    private static readonly string WebRoot = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");

    private static readonly Regex SheetBlock =
        new(@"<FlowSheet\b.*?</FlowSheet>", RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex[] Forbidden =
    [
        new(@"FlowIcon\s+Name=""close""", RegexOptions.Compiled),
        // A × that removes a row item (a tag, a participant) is not a sheet exit, so the glyph alone is not matched —
        // what names the exit is a close-named label.
        new(@"aria-label=""[^""]*Close", RegexOptions.Compiled),
        new(@"class=""[^""]*-close\b", RegexOptions.Compiled),
        new(@"Shared\[""Common\.Close""\]", RegexOptions.Compiled),
    ];

    private static IEnumerable<string> Razor() =>
        WebSources.Enumerate(WebRoot, "*.razor", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"));

    [Fact]
    public void NoFlowSheet_CarriesItsOwnCloseAffordance()
    {
        var offenders = Razor()
            .SelectMany(f => SheetBlock.Matches(File.ReadAllText(WebSources.Resolve(f))).Select(m => (File: f, m.Value)))
            .Where(x => Forbidden.Any(r => r.IsMatch(x.Value)))
            .Select(x => Path.GetRelativePath(WebRoot, x.File))
            .Distinct()
            .OrderBy(x => x)
            .ToList();

        Assert.True(offenders.Count == 0,
            "A sheet closes by swipe-down and a tap outside it — never a ×, a close icon, or a "
            + "«Закрити» button of its own (component-canon §4d, #6831). Remove it from:"
            + Environment.NewLine
            + string.Join(Environment.NewLine, offenders.Select(o => "  - " + o)));
    }

    // Keeps the guard above from being a green lie over an empty set: sheets must actually be FlowSheets,
    // or the scan is checking a rule nobody follows.
    [Fact]
    public void TheSharedSheet_IsActuallyUsed()
    {
        var users = Razor().Count(f => File.ReadAllText(WebSources.Resolve(f)).Contains("<FlowSheet", StringComparison.Ordinal)
                                       && !f.EndsWith("FlowSheetHost.razor", StringComparison.Ordinal));

        Assert.True(users >= 4, $"Expected the pickers to use FlowSheet; found {users}.");
    }

    // A control that looks like the old hand-wired exits, anywhere a sheet's scoped CSS still defines one.
    [Fact]
    public void TheRetiredSheetCloseClasses_AreGoneFromStylesheets()
    {
        var retired = new[] { ".op-sheet-close", ".ftf-sheet-close", ".amp-close", ".fp-close", ".fcal-panel-close", ".fu-ghost", ".fp-settle-scrim" };
        var offenders = WebSources.Enumerate(WebRoot, "*.css", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Where(f => retired.Any(c => File.ReadAllText(WebSources.Resolve(f)).Contains(c, StringComparison.Ordinal)))
            .Select(f => Path.GetRelativePath(WebRoot, f))
            .ToList();

        Assert.True(offenders.Count == 0, "Retired × styles survive in: " + string.Join(", ", offenders));
    }

    // Stripping a sheet's shell rules out of a scoped stylesheet by pattern left two files with an unclosed
    // `@media {` — and a stylesheet that does not close swallows every rule after it in the bundle, on every
    // page, with no error anywhere (#6831: the 390px layout lost all its component styles).
    [Fact]
    public void EveryScopedStylesheet_HasBalancedBraces()
    {
        var offenders = WebSources.Enumerate(WebRoot, "*.css", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Select(f => (File: f, Text: Regex.Replace(File.ReadAllText(WebSources.Resolve(f)), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline)))
            .Where(x => x.Text.Count(c => c == '{') != x.Text.Count(c => c == '}'))
            .Select(x => Path.GetRelativePath(WebRoot, x.File))
            .ToList();

        Assert.True(offenders.Count == 0, "Unbalanced braces in: " + string.Join(", ", offenders));
    }

    // #6851 — the surfaces #6831 left behind. Each was a sheet with its own exit; a regression to a
    // native <dialog> or a hand-drawn scrim brings the per-sheet exit back without tripping the × scan above,
    // because that scan only reads what sits inside a FlowSheet.
    [Theory]
    [InlineData("Components/Shared/FlowUpload.razor")]
    [InlineData("Components/Shared/FlowParticipants.razor")]
    public void TheMigratedSurfaces_AreFlowSheets_NotTheirOwnDialogOrScrim(string relative)
    {
        var text = File.ReadAllText(WebSources.Resolve(Path.Combine(WebRoot, relative.Replace('/', Path.DirectorySeparatorChar))));

        Assert.Contains("<FlowSheet", text, StringComparison.Ordinal);
        Assert.DoesNotContain("<dialog", text, StringComparison.Ordinal);
        Assert.DoesNotContain("-scrim", text, StringComparison.Ordinal);
    }

    // The sign-in screen has no shell dock host, so its email sheet cannot be a FlowSheet; it takes the same
    // close means by the same swipe module instead. The test pins that it still does.
    [Fact]
    public void TheSignInSheet_SwipesAndHandlesEscape_ThroughTheSharedModule()
    {
        var text = File.ReadAllText(WebSources.Resolve(Path.Combine(WebRoot, "Components", "Pages", "Account", "SignInPage.razor")));

        Assert.Contains("sheet-swipe.js", text, StringComparison.Ordinal);
        Assert.Contains("\"Escape\"", text, StringComparison.Ordinal);
        // §4d (owner ruling 2026-10-02): no dock «Закрити». The key this used to pin was the «інші способи»
        // toggle that OPENED the sheet; DEC-156 removed it, and the scrim is what closes the sheet now.
        Assert.DoesNotContain("Common.Close", text, StringComparison.Ordinal);
        Assert.Contains("auth-scrim", text, StringComparison.Ordinal);
    }

    // D52-K18 (#10396): a scroll never closes a sheet. Reading only the sheet's own scrollTop closed a sheet
    // whose body is an inner scroller (always 0 on the sheet itself) after a 60 px scroll up. A drag that STARTED on the handle is the one exception (#7603 layer 4).
    [Fact]
    public void TheSwipeModule_ChecksEveryScrollerUnderTheFinger_AndIgnoresAGestureThatScrolled()
    {
        var text = File.ReadAllText(WebSources.Resolve(Path.Combine(WebRoot, "wwwroot", "js", "sheet-swipe.js")));

        Assert.Contains("n.scrollTop > 0", text, StringComparison.Ordinal);
        Assert.Contains("parentElement", text, StringComparison.Ordinal);
        Assert.Contains("addEventListener('scroll'", text, StringComparison.Ordinal);
        Assert.Contains("if (scrolled && !fromHead) return;", text, StringComparison.Ordinal);
        Assert.DoesNotContain("armed = el.scrollTop <= 0", text, StringComparison.Ordinal);
    }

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
