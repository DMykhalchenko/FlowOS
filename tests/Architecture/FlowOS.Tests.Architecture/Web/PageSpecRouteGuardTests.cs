using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Keeps the page-spec tree (<c>docs/ui/pages/&lt;route&gt;/spec.md</c>) honest against
/// the real routable surface. Every route a page spec declares in its metadata must
/// point at something that actually exists. This catches specs written for renamed,
/// deleted, or never-built routes — the drift where docs drift from implementation.
/// (The reverse direction — every route has a spec — is an aspirational coverage goal
/// filled in as each page gets its washi pass, not yet enforced.)
///
/// "Exists" has TWO forms, because not every user-facing page in this product is a
/// Blazor route (#3052):
///   • an <c>@page</c> directive in the Web component tree, or
///   • a static bundle directory under <c>wwwroot</c> — the Telegram Mini App is served
///     from <c>wwwroot/telegram-miniapp/</c> and has no <c>@page</c> anywhere, because it
///     renders inside Telegram's webview rather than the FlowOS shell.
///
/// The second form is deliberately NOT a keyword escape hatch: the declared path must
/// resolve to a real directory on disk. A spec pointing at a static bundle nobody built
/// still fails, which is the property this guard exists to protect. Widening it to "any
/// spec may opt out" would have made the guard advisory, and an advisory guard is the
/// thing it was written to prevent.
/// </summary>
public sealed class PageSpecRouteGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();
    private static readonly string PagesDocs = Path.Combine(RepoRoot, "docs", "ui", "pages");
    private static readonly string ComponentsRoot =
        Path.Combine(RepoRoot, "src", "Web", "FlowOS.Web", "Components", "Pages");
    private static readonly string WwwRoot =
        Path.Combine(RepoRoot, "src", "Web", "FlowOS.Web", "wwwroot");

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
                    if (known.Contains(route) || IsStaticBundle(m.Groups[1].Value))
                        continue;

                    offenders.Add($"{Path.GetRelativePath(RepoRoot, spec).Replace('\\', '/')}: declares `{m.Groups[1].Value}` (no matching @page, and no static bundle under wwwroot)");
                }
        }

        Assert.True(
            offenders.Count == 0,
            $"Page spec(s) declare routes with no matching @page directive — spec drifted from code:"
            + $"{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    /// <summary>
    /// A declared path counts as real when it resolves to a directory under <c>wwwroot</c> —
    /// e.g. <c>/telegram-miniapp/?t=&lt;tenantId&gt;</c> → <c>wwwroot/telegram-miniapp</c>. The query
    /// string and any placeholder are dropped first; what must exist is the bundle, not the
    /// parameters a caller passes it.
    /// </summary>
    private static bool IsStaticBundle(string declared)
    {
        var path = declared.Split('?')[0].Split('#')[0].Trim('/');
        if (path.Length == 0 || path.Contains(".."))
            return false;

        return Directory.Exists(Path.Combine(WwwRoot, path.Replace('/', Path.DirectorySeparatorChar)));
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
