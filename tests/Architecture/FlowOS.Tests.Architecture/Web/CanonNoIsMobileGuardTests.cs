using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Tier-1 canon guard (TRC-UI-CONTROLS-001): layout adaptation must be driven by CSS
/// container-queries and media-queries, not C# IsMobile branching. Using IsMobile to
/// set element widths bypasses the CSS layout model, creates a rendering mismatch between
/// SSR and interactive modes, and is incompatible with the washi grid canon.
/// </summary>
public sealed class CanonNoIsMobileGuardTests
{
    private static readonly string ComponentsRoot =
        Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components");

    private static readonly Regex IsMobileBranch =
        new(@"@?if\s*\(\s*IsMobile\b", RegexOptions.Compiled);

    [Fact]
    public void WebComponents_HaveNoIsMobileWidthBranching()
    {
        var offenders = WebSourceFiles()
            .Where(file => IsMobileBranch.IsMatch(File.ReadAllText(file)))
            .Select(ToRelative)
            .ToArray();

        Assert.True(
            offenders.Length == 0,
            $"Layout must be CSS/container-query, not C# `if (IsMobile)` branching. " +
            $"Offenders:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    private static IEnumerable<string> WebSourceFiles() =>
        Directory.EnumerateFiles(ComponentsRoot, "*", SearchOption.AllDirectories)
            .Where(p => (p.EndsWith(".razor", StringComparison.OrdinalIgnoreCase)
                      || p.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                     && !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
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
