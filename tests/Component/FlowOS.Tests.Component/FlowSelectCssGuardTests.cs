using System.Text.RegularExpressions;

namespace FlowOS.Tests.Component;

// Guard for #898: the washi select must strip the native control chrome so iOS Safari does not
// render its own system box/chevron. bUnit has no layout engine, so this asserts the committed CSS.
public sealed class FlowSelectCssGuardTests
{
    [Fact]
    public void FlowSelect_StripsNativeChrome_AndDrawsOwnChevron()
    {
        var rule = ExtractRuleBlock(ReadAppCss(), ".flow-select");

        Assert.Contains("appearance: none", rule);
        Assert.Contains("-webkit-appearance: none", rule);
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
