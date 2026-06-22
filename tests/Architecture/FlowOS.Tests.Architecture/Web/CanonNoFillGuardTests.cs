using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Tier-1 canon guard (TRC-UI-CONTROLS-001): nav keys (.dk-key*) and action-deck buttons (.adk)
/// must never use a solid --take fill as background. The active-key state uses --key-press
/// (a neutral press tone); --take is reserved for strokes/icons, not backgrounds, on these elements.
/// A solid take-fill on a key would violate the lightness principle (TRC-UI-LIGHTNESS-001).
/// </summary>
public sealed class CanonNoFillGuardTests
{
    private static readonly string ComponentsRoot =
        Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components");

    private static readonly Regex CssRulePattern =
        new(@"([^{]+)\{([^}]+)\}", RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex SolidTakeFill =
        new(@"background\s*:\s*var\s*\(\s*--take\s*\)", RegexOptions.Compiled);

    [Fact]
    public void NavKeyAndAdkSelectors_HaveNoSolidTakeFillBackground()
    {
        var violations = new List<string>();

        foreach (var file in CssFiles())
        {
            var css = File.ReadAllText(file);
            foreach (Match rule in CssRulePattern.Matches(css))
            {
                var selector = rule.Groups[1].Value;
                var declarations = rule.Groups[2].Value;

                bool isKeyOrAdk = selector.Contains("dk-key") || selector.Contains(".adk");
                if (isKeyOrAdk && SolidTakeFill.IsMatch(declarations))
                    violations.Add($"{ToRelative(file)}: `{selector.Trim()}`");
            }
        }

        Assert.True(
            violations.Count == 0,
            $"Nav keys (.dk-key*) and action-deck buttons (.adk) must not use background:var(--take). " +
            $"Use --key-press for the pressed/active state. Violations:{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");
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
