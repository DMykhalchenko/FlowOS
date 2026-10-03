using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Keeps <c>docs/ui/sitemap.md</c> honest against the routable surface (#6927). The file calls itself the
/// authoritative map and says to update it in the same PR as any route change; nothing enforced that, and it
/// drifted 79 → 86 → 138 routes before anyone compared the two. This guard compares them, in BOTH directions:
/// a route the code serves that the doc does not list, and a route the doc lists that nothing serves.
///
/// <para>The code side is every <c>@page</c> directive under <c>Components/</c> — read from the files rather
/// than from a list of names, for the reason <see cref="SitemapCoverageGuardTests"/> gives about itself: a guard
/// that enumerates its own members can only confirm what its author already knew.</para>
///
/// <para>The doc side is a POSITION, not a pattern (#3063, <see cref="PageSpecRouteGuardTests"/>): the backticked
/// routes in the FIRST cell of a table row. A route mentioned in a note, a blockquote or another cell neither
/// satisfies the guard nor breaks it — otherwise writing "replaces <c>/old</c>" in a prose cell would count as
/// listing <c>/old</c>, and the sentence a spec author naturally writes would fail the build.</para>
///
/// <para><b>What this does NOT check:</b> the <c>Kind</c>, <c>Layout</c> and <c>Auth</c> cells (a wrong
/// <c>Kind</c> is how <c>/me/bookings</c> stayed «page» after it became a redirect), the feed-group and
/// reach-from sections, and anything that is not an <c>@page</c> — minimal-API endpoints, the Telegram Mini App
/// bundle and <c>/sitemap.xml</c> itself (that one is <see cref="SitemapCoverageGuardTests"/>'s).</para>
/// </summary>
public sealed class SitemapDocCoverageGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly string ComponentsRoot =
        Path.Combine(RepoRoot, "src", "Web", "FlowOS.Web", "Components");

    private static readonly string SitemapDoc = Path.Combine(RepoRoot, "docs", "ui", "sitemap.md");

    private static readonly Regex PageDirective =
        new(@"^\s*@page\s+""(?<route>[^""]+)""", RegexOptions.Compiled | RegexOptions.Multiline);

    private static readonly Regex BacktickedRoute =
        new(@"`(?<route>/[^`]*)`", RegexOptions.Compiled);

    [Fact]
    public void EveryRoutablePage_IsListedInSitemapDoc()
    {
        var missing = Missing(RoutablePages(), RoutesListedInDoc());

        Assert.True(
            missing.Count == 0,
            "These routes answer to an @page directive but are not listed in the first cell of any table row in "
            + "docs/ui/sitemap.md. A route must not ship unmapped — add a row (Route, Page, Kind, Layout/Auth) to the "
            + "section it belongs to, or, if the route is new, in the same PR that adds it (#6927). "
            + $"Unlisted: {string.Join(", ", missing)}.");
    }

    [Fact]
    public void EveryRouteListedInSitemapDoc_IsStillRoutable()
    {
        var stale = Missing(RoutesListedInDoc(), RoutablePages());

        Assert.True(
            stale.Count == 0,
            "docs/ui/sitemap.md lists these routes in a table row, but no @page directive serves them — the doc "
            + "has drifted from the code (a renamed, deleted or never-built route). Remove or correct the row. "
            + $"Stale: {string.Join(", ", stale)}.");
    }

    /// <summary>
    /// The instrument can say "no" in both directions, and can say "yes" to routes that really exist. A guard
    /// whose extraction silently returned nothing would pass both facts above for the wrong reason — an empty
    /// set has no difference with anything — so the extraction is proven on routes whose presence is known.
    /// </summary>
    [Fact]
    public void Extraction_FindsKnownRoutesOnBothSides_AndNotABogusOne()
    {
        var code = RoutablePages();
        var doc = RoutesListedInDoc();

        foreach (var control in new[] { "/", "/pricing", "/s/{Slug}", "/me/feed" })
        {
            Assert.Contains(control, code);
            Assert.Contains(control, doc);
        }

        const string bogus = "/this-route-does-not-exist-6927";
        Assert.DoesNotContain(bogus, code);
        Assert.DoesNotContain(bogus, doc);
    }

    [Fact]
    public void Comparison_ReportsARouteMissingFromEitherSide()
    {
        HashSet<string> code = ["/a", "/b", "/c"];
        HashSet<string> doc = ["/a", "/b", "/stale"];

        Assert.Equal(["/c"], Missing(code, doc));
        Assert.Equal(["/stale"], Missing(doc, code));
        Assert.Empty(Missing(code, code));
    }

    [Fact]
    public void DocParsing_TakesTheFirstCellOnly_NotProseOrOtherCells()
    {
        var lines = new[]
        {
            "| Route | Page | Kind | Auth |",
            "|---|---|---|---|",
            "| `/listed` · `/also-listed` | `Some/Page.razor` | `page` | anon — replaces `/mentioned-in-prose` |",
            "A paragraph naming `/not-in-a-table` is not a declaration.",
            "> | `/in-a-blockquote` | x | y | z |",
        };

        var routes = RoutesFromTableRows(lines);

        Assert.Equal(["/also-listed", "/listed"], routes.OrderBy(r => r, StringComparer.Ordinal));
    }

    private static HashSet<string> RoutablePages() =>
        Directory.EnumerateFiles(ComponentsRoot, "*.razor", SearchOption.AllDirectories)
            .Where(p => !IsBuildArtifact(p))
            .SelectMany(p => PageDirective.Matches(File.ReadAllText(p)).Select(m => m.Groups["route"].Value))
            .ToHashSet(StringComparer.Ordinal);

    private static HashSet<string> RoutesListedInDoc() => RoutesFromTableRows(File.ReadLines(SitemapDoc));

    private static HashSet<string> RoutesFromTableRows(IEnumerable<string> lines)
    {
        var routes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in lines)
        {
            if (!line.StartsWith('|'))
                continue;

            var cells = line.Split('|');
            if (cells.Length < 2)
                continue;

            foreach (Match m in BacktickedRoute.Matches(cells[1]))
                routes.Add(m.Groups["route"].Value);
        }

        return routes;
    }

    private static List<string> Missing(HashSet<string> expected, HashSet<string> present) =>
        expected.Where(r => !present.Contains(r)).OrderBy(r => r, StringComparer.Ordinal).ToList();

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
