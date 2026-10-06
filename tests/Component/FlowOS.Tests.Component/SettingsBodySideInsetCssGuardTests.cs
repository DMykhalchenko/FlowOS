using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #2707 — the settings page's SettingsPage.razor.css (one per role until #6951 unified them) overrides SettingsShell.razor.css's own `.ss-body` rule
// to add dock-clearance bottom padding, and both copies used the 3-value shorthand `14px 0 180px`,
// which zeros left AND right along with the top — cancelling the side inset SettingsShell's own rule
// supplies (var(--space-4)). Every control on every settings page sat edge-to-edge on mobile as a
// result. This guard reads the CSS source (not rendered output) so a future dock-clearance tweak can't
// silently drop the horizontal padding argument again.
public sealed class SettingsBodySideInsetCssGuardTests
{
    [Theory]
    [InlineData("Settings")]
    public void SettingsSurface_SsBodyOverride_KeepsANonZeroSideInset(string rolePageFolder)
    {
        var css = ReadCss(rolePageFolder);
        var rule = ExtractRuleBlock(css, ".settings-surface ::deep .ss-body");

        var padding = ExtractDeclaration(rule, "padding");
        var parts = padding.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        Assert.True(parts.Length >= 2, $"padding shorthand '{padding}' has no horizontal component");
        Assert.NotEqual("0", parts[1]);
        Assert.NotEqual("0px", parts[1]);
    }

    private static string ReadCss(string rolePageFolder)
    {
        var path = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web",
            "Components", "Pages", rolePageFolder, "SettingsPage.razor.css");
        Assert.True(File.Exists(path), $"SettingsPage.razor.css not found at {path}");
        return File.ReadAllText(path);
    }

    private static string ExtractRuleBlock(string css, string selector)
    {
        var match = Regex.Match(css, Regex.Escape(selector) + @"\s*\{(?<body>[^}]*)\}");
        Assert.True(match.Success, $"CSS rule '{selector}' not found");
        return match.Groups["body"].Value;
    }

    private static string ExtractDeclaration(string ruleBody, string property)
    {
        var match = Regex.Match(ruleBody, $@"(?<![-\w]){Regex.Escape(property)}\s*:\s*(?<value>[^;]+);");
        Assert.True(match.Success, $"Declaration '{property}' not found in rule body");
        return match.Groups["value"].Value.Trim();
    }

    private static string FindRepoRoot()
    {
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
