using System.Text.RegularExpressions;

namespace FlowOS.Tests.Component;

// Reduced by #3389 to the half NativeControlChromeGuardTests cannot express.
//
// This guard began as the whole answer to #898 — strip the native chrome, draw a washi chevron —
// and it was bound to the selector .flow-select, so it watched one door while the same defect was
// filed five more times behind others (#1981, #2767, #2835, #3301, #3374). The CHROME STRIP is a
// rule over every native control, and it now lives in NativeControlChromeGuardTests, which
// discovers the controls instead of naming them.
//
// The CHEVRON is not that rule, which is why this test survives rather than being deleted: §2 asks
// a select for «line + chevron», but FlowDateTimeField's HH:MM pair deliberately draws none — two
// chevrons inside «12 : 30» would decorate a number. A rule with two legitimate shapes cannot be
// enumerated without an allowlist that encodes taste, so the chevron stays asserted on the one
// control whose canon demands it. bUnit has no layout engine, so this reads the committed CSS.
public sealed class FlowSelectCssGuardTests
{
    [Fact]
    public void FlowSelect_DrawsItsOwnChevron()
    {
        var rule = ExtractRuleBlock(ReadAppCss(), ".flow-select");

        Assert.Contains("background-image:", rule);
    }

    private static string ReadAppCss()
    {
        var path = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "wwwroot", "css", "app.css");
        Assert.True(File.Exists(path), $"app.css not found at {path}");
        return File.ReadAllText(path);
    }

    private static string ExtractRuleBlock(string css, string selector)
    {
        // Anchor on the selector at the start of a rule so `.flow-select` does not match
        // `[data-theme="dark"] .flow-select` or `.flow-select:focus-visible`.
        var match = Regex.Match(css, @"(?<![\w.\-\]])" + Regex.Escape(selector) + @"\s*\{(?<body>[^}]*)\}");
        Assert.True(match.Success, $"CSS rule '{selector}' not found in app.css");
        return match.Groups["body"].Value;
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
