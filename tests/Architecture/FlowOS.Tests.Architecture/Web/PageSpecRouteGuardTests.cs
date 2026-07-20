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
///
/// <para><b>#3063 — A DECLARATION IS A POSITION, NOT A PATTERN.</b> This guard used to pull
/// every backticked path off the <c>**Route**</c> line, so metadata and prose were read
/// alike. They share that line: <c>admin/schedule</c>'s cell names the create/edit forms
/// after the route, and <c>account/settings</c> declares <c>none</c> and then mentions a
/// deep-link fallback. Ten of the 78 route lines carry such a mention. It passed only
/// because those paths happened to exist — the waiting failure was a spec writing
/// "replaces <c>/old/route</c>", which fails on a route nobody declared and that was named
/// precisely because it was REMOVED. The natural fix for that report is to stop writing
/// the sentence, which is a guard editing the documentation.
///
/// So the declaration is now taken from the METADATA POSITION — the head of the route
/// cell — and everything after it is prose. The same rule reads the same way for the
/// other two guards of this shape (see <c>docs/process/quality-gates.md</c> → "A guard
/// that reads source must distinguish a declaration from a mention"): a comment is one
/// kind of mention, same-line prose is another.
///
/// A cell that declares neither a route nor <c>none</c> is reported rather than skipped.
/// Position-based parsing fails silently when the position changes, and silence in a
/// guard reads as a pass — so reformatting the table cannot quietly switch it off.</para>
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

    // The declaration, and only the declaration: a backticked path at the HEAD of the route
    // cell. Anchoring to `**Route** |` is what makes this positional — a second backtick later
    // on the line cannot match, because the anchor has already been consumed.
    private static readonly Regex DeclaredRouteCell =
        new(@"\*\*Routes?\*\*\s*\|\s*`(/[^`]*)`", RegexOptions.Compiled);

    // The one legitimate way to declare no route at all: `| **Route** | none — ... |`
    // (account/settings is a conceptual path whose only literal route is a deep-link fallback).
    private static readonly Regex DeclaresNoRouteCell =
        new(@"\*\*Routes?\*\*\s*\|\s*none\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);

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
            var label = Path.GetRelativePath(RepoRoot, spec).Replace('\\', '/');
            offenders.AddRange(Offenders(label, File.ReadLines(spec), Exists));
        }

        bool Exists(string declared) => known.Contains(Normalize(declared)) || IsStaticBundle(declared);

        Assert.True(
            offenders.Count == 0,
            $"Page spec(s) declare routes with no matching @page directive — spec drifted from code:"
            + $"{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    /// <summary>
    /// The route a spec DECLARES, or null when it declares none. Only the head of the route
    /// cell is read; a backticked path anywhere after it is prose about some other route.
    /// </summary>
    internal static string? DeclaredRoute(string line)
    {
        var m = DeclaredRouteCell.Match(line);
        return m.Success ? m.Groups[1].Value : null;
    }

    /// <summary>
    /// The findings for one spec, expressed over lines and an existence predicate so the rule
    /// can be driven by fixtures instead of only by the repository it happens to be scanning.
    /// A guard whose logic is reachable only through the real tree can be proved to stay quiet,
    /// never to still speak — which is the failure this narrowing had to avoid.
    /// </summary>
    internal static IReadOnlyList<string> Offenders(
        string specLabel, IEnumerable<string> lines, Func<string, bool> routeExists)
    {
        var offenders = new List<string>();
        foreach (var line in lines.Where(l => RouteMetaLine.IsMatch(l)))
        {
            var declared = DeclaredRoute(line);
            if (declared is null)
            {
                // Not "no route" — "no route AND not the documented way of saying so". Skipping
                // here instead would let a reformatted cell disable the check with no failure.
                if (!DeclaresNoRouteCell.IsMatch(line))
                    offenders.Add(
                        $"{specLabel}: the **Route** cell declares neither a `/route` at its head nor `none` "
                        + $"— the guard reads the metadata position, so this route is UNCHECKED: {line.Trim()}");
                continue;
            }

            if (!routeExists(declared))
                offenders.Add($"{specLabel}: declares `{declared}` (no matching @page, and no static bundle under wwwroot)");
        }

        return offenders;
    }

    [Theory]
    // The ordinary case: the cell is the route and nothing else.
    [InlineData("| **Route** | `/admin/settings` |", "/admin/settings")]
    // Prose follows the declaration on the same line — the real admin/schedule spec. The two
    // form routes named after the em-dash are MENTIONS: they belong to other specs.
    [InlineData("| **Route** | `/admin/schedule` — **a redirect, not a screen**. The create/edit forms (`/admin/schedule/new`, `/admin/schedule/{SlotId:guid}/edit`) are unchanged (page-canon §6). |", "/admin/schedule")]
    // The failure this issue was filed for: a route named because it was REMOVED.
    [InlineData("| **Route** | `/practitioner/calendar` — replaces `/admin/schedule/legacy`, deleted in #3067 |", "/practitioner/calendar")]
    // account/settings: declares nothing, then mentions a deep-link fallback in prose.
    [InlineData("| **Route** | none — conceptual path only, see Purpose; the one literal route under this path is `/account/settings/security` (a deep-link fallback) |", null)]
    public void DeclaredRoute_ReadsTheMetadataPositionAndNotTheProse(string line, string? expected)
        => Assert.Equal(expected, DeclaredRoute(line));

    [Fact]
    public void ARemovedRouteMentionedInProse_IsNotEnforced()
    {
        var line = "| **Route** | `/practitioner/calendar` — replaces `/admin/schedule/legacy`, deleted in #3067 |";

        // Only the declared route is asked about; the removed one is never looked up.
        Assert.Empty(Offenders("fixture/spec.md", [line], r => r == "/practitioner/calendar"));
    }

    [Fact]
    public void AGenuinelyMissingRoute_IsStillReported()
    {
        // The narrowing must not have bought its silence by going blind: a spec whose OWN
        // declared route does not exist is the whole point of the guard and still fails.
        var offenders = Offenders("fixture/spec.md", ["| **Route** | `/admin/never-built` |"], _ => false);

        Assert.Single(offenders);
        Assert.Contains("/admin/never-built", offenders[0]);
    }

    [Fact]
    public void ARouteCellInAnUnreadableShape_FailsRatherThanGoesQuiet()
    {
        // Bold-wrapping the path moves it off the metadata position. The route is then unchecked,
        // so the guard must say so — a positional parser's silence would otherwise read as a pass.
        var offenders = Offenders("fixture/spec.md", ["| **Route** | **`/admin/settings`** |"], _ => true);

        Assert.Single(offenders);
        Assert.Contains("UNCHECKED", offenders[0]);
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
