using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Guards page-canon §6 → <i>"The graph is the canon; the individual page specs are not"</i> (#3720):
/// every anonymous storefront page has a decision recorded about where it hands the visitor onward.
/// </summary>
/// <remarks>
/// <para>
/// This guard exists because of HOW the five missing edges of #3720 were missed. Each of the four
/// pages rendered correctly, passed its own review, and had its own spec — and four of the five edges
/// were absent from the specs too. A per-page check cannot catch that, because <b>an edge is not a
/// property of a page</b>: nothing about <c>/pages/{tenant}/{page}</c> read in isolation looks
/// incomplete, and whether it is a dead end depends on a <i>different</i> page's link list.
/// </para>
/// <para>
/// So this guard does the one thing a per-page review structurally cannot: it enumerates the
/// <b>surface</b> — every anonymous page in the funnel, from the filesystem — and requires each one
/// to be classified. It does NOT check that a link is rendered; that is the component suite's job
/// (<c>StorefrontDiscoveryGraphTests</c>, which asserts on rendered link lists). What it checks is
/// that nobody added a storefront page without anyone deciding whether it is a dead end. A new
/// public page fails here until it is named below.
/// </para>
/// <para>
/// The classification is deliberately coarse — <i>has an onward edge</i> vs <i>terminal, and here is
/// why</i>. A finer table would drift from the code and become a second, weaker source of truth
/// alongside the canon.
/// </para>
/// </remarks>
public sealed class StorefrontDiscoveryGraphCoverageTests
{
    private static readonly string PublicPagesDir = Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Public");

    private static readonly Regex AllowAnonymous = new(@"@attribute\s+\[AllowAnonymous\]", RegexOptions.Compiled);
    private static readonly Regex PageRoute = new(@"@page\s+""", RegexOptions.Compiled);

    /// Storefront pages that carry the visitor onward, with the edge each owes (page-canon §6 table).
    private static readonly Dictionary<string, string> EdgesOwed = new(StringComparer.Ordinal)
    {
        ["PractitionerDirectoryPage.razor"] = "rows → /p/{slug} and /s/{slug}",
        ["StudioPublicHomePage.razor"] = "→ /s/{slug}/classes, /pages/{slug}/{page}, /p/{slug}",
        ["StudioClassesPage.razor"] = "→ /s/{slug} (back), /s/{slug}/book/{id}",
        ["PublicContentPage.razor"] = "→ /s/{tenant} (back, via the tenant-name eyebrow)",
        ["PractitionerPublicProfilePage.razor"] = "→ /p/{slug}/pages/{page}",
        ["PlatformContentPublicPage.razor"] = "→ /p/{slug} (back-to-author)",
    };

    /// Anonymous pages that are correctly terminal — each with the reason it owes no onward edge.
    private static readonly Dictionary<string, string> Terminal = new(StringComparer.Ordinal)
    {
        ["LegalDocumentPage.razor"] = "/privacy — a platform instrument, not a storefront page: it belongs to no studio or practitioner, so there is no 'back' that is anywhere in particular",
        // Terminal because of WHO it addresses — a prospective host, not a visitor browsing the
        // storefront — and NOT because "the submission is the onward movement", which was this entry's
        // first justification and rested on a mechanism that does not exist: `ConversionLeadCaptured`
        // has zero `IOutboxEventHandler` subscribers, so nothing reads what the form collects (#3727,
        // found by this guard surfacing the page as unclassified). Caught in review on #3743. If #3727
        // resolves by taking the page off the public surface, delete this entry; if it resolves by
        // building a read path, the classification stands and this note can lose the caveat.
        ["ConversionFormPage.razor"] = "/bring-flowos — addressed to a prospective HOST, not a storefront visitor: it belongs to no studio or practitioner, so there is no onward edge it owes. See #3727 for the separate question of whether it should be publicly reachable at all",
    };

    // Note on what is NOT here: the booking route (`/s/{Slug}/book/{SlotId}`, BookingPage.razor) is
    // [Authorize], so the sweep does not see it and it needs no entry. That is the conversion point
    // (page-canon §137), deliberately outside the anonymous discovery graph.

    [Fact]
    public void EveryAnonymousStorefrontPage_HasADiscoveryGraphDecisionRecorded()
    {
        var unclassified = AnonymousPublicPages()
            .Select(page => page.Name)
            .Where(name => !EdgesOwed.ContainsKey(name) && !Terminal.ContainsKey(name))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            unclassified.Length == 0,
            "A new anonymous public page exists with no decision recorded about where it hands the visitor "
            + "onward (page-canon §6 → 'The graph is the canon', #3720). Every storefront page is a LANDING "
            + "page — visitors arrive from Instagram, search or /practitioners, never by walking inward — so "
            + "a page with no onward edge is a dead end for whoever landed on it.\n"
            + "Add each page below either to EdgesOwed (with the edge, and a rendered-link assertion in "
            + "StorefrontDiscoveryGraphTests) or to Terminal (with the reason it owes none).\n"
            + $"Unclassified: {string.Join(", ", unclassified)}.");
    }

    /// <summary>
    /// The control. The guard above passes when it inspects nothing at all — a moved directory, a
    /// renamed attribute, a regex that stopped matching — and an empty sweep is indistinguishable from
    /// a fully classified one. This asserts the instrument still sees the funnel, and that both halves
    /// of its classification are actually populated by the sweep rather than by the table.
    /// </summary>
    [Fact]
    public void Guard_SeesTheStorefrontItPolices()
    {
        var pages = AnonymousPublicPages().Select(page => page.Name).ToArray();

        Assert.Contains("StudioPublicHomePage.razor", pages);
        Assert.Contains("PublicContentPage.razor", pages);
        Assert.Contains("PractitionerDirectoryPage.razor", pages);

        // Every name in both tables must be a page the sweep actually found. A table entry for a page
        // that no longer exists is a classification nobody can violate — it would quietly shrink what
        // the guard covers while the guard stayed green.
        var stale = EdgesOwed.Keys.Concat(Terminal.Keys)
            .Where(name => !pages.Contains(name))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            stale.Length == 0,
            $"Named in the discovery-graph tables but not found in the funnel: {string.Join(", ", stale)}. "
            + "Delete the entry, or fix the sweep.");
    }

    private static IEnumerable<(string Name, string Markup)> AnonymousPublicPages() =>
        Directory
            .EnumerateFiles(PublicPagesDir, "*.razor", SearchOption.AllDirectories)
            .Select(file => (Name: Path.GetFileName(file), Markup: File.ReadAllText(file)))
            .Where(page => PageRoute.IsMatch(page.Markup) && AllowAnonymous.IsMatch(page.Markup));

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
