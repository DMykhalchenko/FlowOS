using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Keeps the page-spec tree (<c>docs/ui/pages/&lt;route&gt;/spec.md</c>) honest against
/// the real routable surface. Every route a page spec declares in its metadata must
/// exist as an <c>@page</c> directive in the Web component tree. This catches specs
/// written for renamed, deleted, or never-built routes — the drift where docs drift
/// from implementation. (The reverse direction — every route has a spec — is an
/// aspirational coverage goal filled in as each page gets its washi pass, not yet
/// enforced.)
/// </summary>
public sealed class PageSpecRouteGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();
    private static readonly string PagesDocs = Path.Combine(RepoRoot, "docs", "ui", "pages");
    private static readonly string ComponentsRoot =
        Path.Combine(RepoRoot, "src", "Web", "FlowOS.Web", "Components", "Pages");

    private static readonly Regex PageDirective =
        new(@"@page\s+""([^""]+)""", RegexOptions.Compiled);
    private static readonly Regex RouteMetaLine =
        new(@"\*\*Routes?\*\*", RegexOptions.Compiled);
    private static readonly Regex BacktickRoute =
        new(@"`(/[^`]*)`", RegexOptions.Compiled);
    private static readonly Regex Param =
        new(@"\{[^}]*\}", RegexOptions.Compiled);

    [Fact]
    public void EveryPageSpecRoute_ExistsInCode()
    {
        if (!Directory.Exists(PagesDocs))
            return;

        var known = Directory.EnumerateFiles(ComponentsRoot, "*.razor", SearchOption.AllDirectories)
            .Where(p => !IsBuildArtifact(p))
            .SelectMany(p => PageDirective.Matches(File.ReadAllText(p)))
            .Select(m => Normalize(m.Groups[1].Value))
            .ToHashSet(StringComparer.Ordinal);

        var offenders = new List<string>();
        foreach (var spec in Directory.EnumerateFiles(PagesDocs, "spec.md", SearchOption.AllDirectories))
        {
            foreach (var line in File.ReadLines(spec).Where(l => RouteMetaLine.IsMatch(l)))
                foreach (Match m in BacktickRoute.Matches(line))
                {
                    var route = Normalize(m.Groups[1].Value);
                    if (!known.Contains(route))
                        offenders.Add($"{Path.GetRelativePath(RepoRoot, spec).Replace('\\', '/')}: declares `{m.Groups[1].Value}` (no matching @page)");
                }
        }

        Assert.True(
            offenders.Count == 0,
            $"Page spec(s) declare routes with no matching @page directive — spec drifted from code:"
            + $"{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    private static string Normalize(string route)
    {
        var r = Param.Replace(route.Split('#')[0].TrimEnd('/'), "{}").ToLowerInvariant();
        return r.Length == 0 ? "/" : r;
    }

    private static bool IsBuildArtifact(string path) =>
        path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
        || path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}");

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
