using System.Text.RegularExpressions;

namespace FlowOS.Tests.Component;

// Guard for #1778: the settings/disciplines drum surface must sit flush under the app header and
// span full width. It does so by collapsing the .flow-content shell padding — the same full-bleed
// treatment the app-shell view gets — for both the mounted gate (.disc-gate--shell) and its loading
// placeholder (.disc-loading), so the collapse doesn't flash a layout shift on first paint. bUnit
// has no layout engine, so this asserts the committed CSS rule (and the class that triggers it)
// rather than computed layout.
public sealed class DisciplineGateFullBleedGuardTests
{
    [Theory]
    [InlineData(".disc-gate--shell")]
    [InlineData(".disc-loading")]
    public void FullBleedRule_CollapsesShellPadding_ForDrumSurface(string triggerSelector)
    {
        var body = ExtractFullBleedRuleBodyFor(ReadAppCss(), triggerSelector);

        // Exact, not substring: `padding: 0 1rem` (horizontal padding restored) would re-inset the
        // band and must fail the guard.
        Assert.Equal("padding: 0;", body);
    }

    [Fact]
    public void DisciplineGate_Markup_EmitsTheShellClass_TheRuleTargets()
    {
        // The CSS rule is inert unless the component actually carries the class the :has() matches;
        // tie the guard to the emitter so a class rename can't silently regain shell padding.
        var razor = File.ReadAllText(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Shared", "DisciplineGate.razor"));

        Assert.Contains("disc-gate--shell", razor);
    }

    // Finds the `padding: 0` rule whose selector list includes `.flow-content:has(<trigger>)`,
    // tolerating a grouped (comma-separated) selector so the three full-bleed surfaces can be DRY'd
    // into one rule without breaking this guard.
    private static string ExtractFullBleedRuleBodyFor(string css, string triggerSelector)
    {
        var pattern = @"\.flow-content:has\(" + Regex.Escape(triggerSelector) + @"\)[^{}]*\{(?<body>[^}]*)\}";
        var match = Regex.Match(css, pattern);
        Assert.True(match.Success, $"No full-bleed rule found targeting '{triggerSelector}' in app.css");
        return match.Groups["body"].Value.Trim();
    }

    private static string ReadAppCss()
    {
        var path = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "wwwroot", "css", "app.css");
        Assert.True(File.Exists(path), $"app.css not found at {path}");
        return File.ReadAllText(path);
    }

    private static string FindRepoRoot()
    {
        // Honour REPO_ROOT first: under the CI container's --artifacts-path the test binaries live
        // outside the source tree, so walking up from BaseDirectory can't find FlowOS.sln (#918).
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;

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
