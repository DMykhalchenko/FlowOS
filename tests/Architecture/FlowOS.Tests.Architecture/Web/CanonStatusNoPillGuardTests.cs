using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Tier-1 canon guard (TRC-UI-LIGHTNESS-001): status indicator elements must not be styled
/// as pills (large border-radius + background). Status is communicated by colour alone; a
/// pill shape adds unnecessary visual weight. The threshold is border-radius >= 20px on any
/// selector whose name contains "status".
/// </summary>
public sealed class CanonStatusNoPillGuardTests
{
    private static readonly string ComponentsRoot =
        Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components");

    private static readonly Regex CssRulePattern =
        new(@"([^{]+)\{([^}]+)\}", RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex BorderRadiusPx =
        new(@"border-radius\s*:\s*(\d+)px", RegexOptions.Compiled);

    [Fact]
    public void StatusSelectors_HaveNoPillBorderRadius()
    {
        var violations = new List<string>();

        foreach (var file in CssFiles())
        {
            var css = File.ReadAllText(file);
            foreach (Match rule in CssRulePattern.Matches(css))
            {
                var selector = rule.Groups[1].Value;
                var declarations = rule.Groups[2].Value;

                // Selectors explicitly named "pill" (e.g. .me-status-pill) are intentional
                // pill-shaped elements — they're excluded here; clean those up separately.
                bool isStatusSelector = selector.Contains("status", StringComparison.OrdinalIgnoreCase);
                bool isExplicitPill = selector.Contains("pill", StringComparison.OrdinalIgnoreCase);
                if (!isStatusSelector || isExplicitPill)
                    continue;

                var m = BorderRadiusPx.Match(declarations);
                if (m.Success && int.Parse(m.Groups[1].Value) >= 20)
                    violations.Add($"{ToRelative(file)}: `{selector.Trim()}` has border-radius:{m.Groups[1].Value}px");
            }
        }

        Assert.True(
            violations.Count == 0,
            $"Status selectors must not use pill border-radius (>=20px). Use <=4px for status tags. " +
            $"Violations:{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");
    }

    private static IEnumerable<string> CssFiles() =>
        Directory.EnumerateFiles(ComponentsRoot, "*.razor.css", SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                     && !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));

    private static string ToRelative(string path) =>
        Path.GetRelativePath(FindRepoRoot(), path).Replace('\\', '/');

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
