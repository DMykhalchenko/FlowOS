using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Guards page-canon §130/§137: the anonymous public funnel is served on <c>LandingLayout</c>, never
/// the authenticated <c>MainLayout</c> shell. A public page that omits <c>@layout LandingLayout</c>
/// (and so falls back to MainLayout) fails here.
/// </summary>
/// <remarks>
/// <para>
/// The guard enumerates the <b>surface</b> — every anonymous page under
/// <c>Components/Pages/Public/</c> — rather than a list of route prefixes. It used to match
/// <c>@page "/(p|s|pages)/…"</c> plus the two bare legal routes, which meant it was green for every
/// public route nobody had remembered to add to the regex: <c>/practitioners</c> (#3599) would have
/// shipped entirely unguarded, and the guard would have said nothing. A guard that names its members
/// can only ever confirm what its author already knew.
/// </para>
/// <para>
/// <c>[AllowAnonymous]</c> is the predicate because it is the thing that actually makes a page part
/// of the funnel. <c>BookingPage</c> (the conversion point, page-canon §137) was <c>[Authorize]</c>
/// until #3794, when it moved to <c>[AllowAnonymous]</c> so an anonymous visitor could be told WHY a
/// slot refuses (already started, doesn't exist) before the sign-in wall — the wall itself now lives
/// inside the page's own code, not the routing attribute. It is correctly in scope of this sweep as
/// of that change, and it already carried `@layout LandingLayout`, so nothing here needed to move.
/// </para>
/// </remarks>
public sealed class PublicFunnelLandingLayoutGuardTests
{
    private static readonly string PublicPagesDir = Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Public");

    private static readonly Regex AllowAnonymous =
        new(@"@attribute\s+\[AllowAnonymous\]", RegexOptions.Compiled);

    private static readonly Regex LandingLayout =
        new(@"@layout\s+(LandingLayout|DocumentLayout|ReadingLayout)\b", RegexOptions.Compiled);

    private static readonly Regex PageRoute =
        new(@"@page\s+""", RegexOptions.Compiled);

    [Fact]
    public void AnonymousPublicPages_AreServedOnLandingLayout()
    {
        var offenders = AnonymousPublicPages()
            .Where(page => !LandingLayout.IsMatch(page.Markup))
            .Select(page => page.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            offenders.Length == 0,
            "Every [AllowAnonymous] page under Components/Pages/Public must declare `@layout LandingLayout` "
            + "(or `DocumentLayout`, the strip-free reading frame of the Contacts/DataDeletion/LegalDoc boards, #8389, or `ReadingLayout`, the bare frame of the ContentPage article board, #9322) "
            + "(page-canon §130/§137) — otherwise it falls back to the authenticated MainLayout shell. "
            + $"Offenders: {string.Join(", ", offenders)}.");
    }

    /// <summary>
    /// The guard above passes when it inspects nothing at all — a moved directory, a renamed
    /// attribute, a regex that stopped matching. This is the control: it asserts the instrument can
    /// still see the funnel it claims to police, naming pages that have been anonymous since before
    /// the guard existed.
    /// </summary>
    [Fact]
    public void Guard_SeesTheFunnelItPolices()
    {
        var pages = AnonymousPublicPages().Select(page => page.Name).ToArray();

        Assert.Contains("PractitionerPublicProfilePage.razor", pages);
        Assert.Contains("StudioClassesPage.razor", pages);
        Assert.Contains("LegalDocumentPage.razor", pages);

        // #3794 — BookingPage moved to [AllowAnonymous]; it must now be swept up like any other public
        // page (and the guard above holds it to `@layout LandingLayout`, which it already declared).
        Assert.Contains("BookingPage.razor", pages);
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
