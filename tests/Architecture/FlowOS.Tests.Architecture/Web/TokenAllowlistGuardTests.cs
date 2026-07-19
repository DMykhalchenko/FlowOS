using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Ratchet guard for design-token drift. Component CSS must only use CSS custom
/// properties that are defined in the shared theme (<c>wwwroot/css/*.css</c>, whose
/// source of truth is <c>radzen-theme.css :root</c>) or locally in the same file.
///
/// A live scan found 33 orphan tokens — custom properties used but defined nowhere
/// canonical (a parallel <c>--color-*</c> / <c>--sp-*</c> vocabulary, etc.). Those are
/// grandfathered in <see cref="KnownOrphans"/> so the build stays green, but the set
/// is a ratchet: any NEW orphan fails this test. The baseline must only ever shrink —
/// triage each entry (promote into the theme, or replace with a washi token) and delete
/// it from the list. See docs/ui/_drafts/consolidation-plan.md (token triage backlog).
/// </summary>
public sealed class TokenAllowlistGuardTests
{
    private static readonly string WebRoot =
        Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");

    private static readonly Regex TokenDef =
        new(@"(--[A-Za-z0-9_-]+)\s*:", RegexOptions.Compiled);

    private static readonly Regex TokenUse =
        new(@"var\(\s*(--[A-Za-z0-9_-]+)", RegexOptions.Compiled);

    private static readonly Regex Comments =
        new(@"/\*.*?\*/", RegexOptions.Compiled | RegexOptions.Singleline);

    // Baseline of grandfathered orphans. The original 33 (2026-06-27 scan) were promoted
    // into radzen-theme.css :root (washi aliases + new radii/rose families), so the baseline
    // is now EMPTY: every token must resolve to the theme. It may never grow — a new orphan
    // means: define it in the theme, or use an existing washi token.
    private static readonly HashSet<string> KnownOrphans = new(StringComparer.Ordinal);

    [Fact]
    public void ComponentCss_UsesNoTokensOutsideThemeOrBaseline()
    {
        var defined = SharedThemeTokens();

        var newOrphans = new SortedSet<string>(StringComparer.Ordinal);
        var where = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var file in CssUsageFiles())
        {
            // #3056 — comments are stripped before the scan, and that is not tidiness. A comment
            // EXPLAINING a token reads as a use of it: this guard failed on `--el` when the only two
            // occurrences left in FlowCard.razor.css were a stale doc line and a comment describing the
            // very token that had just been removed. A guard that reads prose reports documentation as a
            // defect, and the fix for the report is then to stop writing the documentation.
            var text = Comments.Replace(File.ReadAllText(file), string.Empty);
            var local = TokenDef.Matches(text).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
            foreach (Match m in TokenUse.Matches(text))
            {
                var token = m.Groups[1].Value;
                if (defined.Contains(token) || local.Contains(token) || KnownOrphans.Contains(token))
                    continue;
                newOrphans.Add(token);
                where.Add($"{token}  in  {ToRelative(file)}");
            }
        }

        Assert.True(
            newOrphans.Count == 0,
            $"New orphan design tokens (used but not defined in theme nor a grandfathered baseline). "
            + $"Define them in radzen-theme.css / design-tokens.md, or use an existing washi token:"
            + $"{Environment.NewLine}{string.Join(Environment.NewLine, where)}");
    }

    private static HashSet<string> SharedThemeTokens()
    {
        var dir = Path.Combine(WebRoot, "wwwroot", "css");
        var defined = new HashSet<string>(StringComparer.Ordinal);
        foreach (var css in Directory.EnumerateFiles(dir, "*.css", SearchOption.TopDirectoryOnly))
            foreach (Match m in TokenDef.Matches(File.ReadAllText(css)))
                defined.Add(m.Groups[1].Value);
        return defined;
    }

    private static IEnumerable<string> CssUsageFiles()
    {
        var components = Path.Combine(WebRoot, "Components");
        foreach (var f in Directory.EnumerateFiles(components, "*.razor.css", SearchOption.AllDirectories))
            if (!IsBuildArtifact(f)) yield return f;

        var sharedCss = Path.Combine(WebRoot, "wwwroot", "css");
        foreach (var f in Directory.EnumerateFiles(sharedCss, "*.css", SearchOption.TopDirectoryOnly))
            yield return f;
    }

    private static bool IsBuildArtifact(string path) =>
        path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
        || path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}");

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
