using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Guards page-canon §8: <c>LandingLayout</c> owns the public surface's chrome — the skip link, the
/// <c>&lt;header class="lp-nav"&gt;</c> banner and the <c>&lt;main id="lp-main"&gt;</c> landmark. A
/// page under that layout authors its content, never the bar above it (#3612).
/// </summary>
/// <remarks>
/// <para>
/// This is the state #3612 was filed about, stated as a test: <c>/</c> authored its own banner and
/// every other public page had none, so a visitor arriving on <c>/p/{slug}</c> or
/// <c>/practitioners</c> from search saw neither product identity nor a way home. Moving the bar
/// into the layout fixes today's pages; this guard is what stops the next page from re-inventing one
/// — the "parallel pattern" the canon forbids, which is how the split arose in the first place.
/// </para>
/// <para>
/// It enumerates the <b>surface</b> — every page declaring <c>@layout LandingLayout</c>, wherever it
/// lives — rather than naming Home. A guard written as "Home has no header" would be green for the
/// second page that grows one, which is the only failure mode that matters here.
/// </para>
/// </remarks>
public sealed class PublicChromeOwnershipGuardTests
{
    private static readonly string PagesDir = Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages");

    private static readonly Regex LandingLayout =
        new(@"@layout\s+LandingLayout\b", RegexOptions.Compiled);

    // The chrome elements, each matched by what makes it chrome rather than content. A page-level
    // <header> is legitimate — LegalDocumentPage's title block is one — so the banner is matched by
    // its `lp-nav` class, not by the tag.
    private static readonly (string What, Regex Pattern)[] LayoutOwnedChrome =
    [
        ("the .lp-nav banner", new Regex(@"<header[^>]*\bclass\s*=\s*""[^""]*\blp-nav\b", RegexOptions.Compiled)),
        ("the #lp-main landmark", new Regex(@"<main[^>]*\bid\s*=\s*""lp-main""", RegexOptions.Compiled)),
        ("the .lp-skip link", new Regex(@"\bclass\s*=\s*""[^""]*\blp-skip\b", RegexOptions.Compiled)),
    ];

    [Fact]
    public void PublicPages_DoNotAuthorTheirOwnChrome()
    {
        var offenders =
            (from page in LandingLayoutPages()
             from chrome in LayoutOwnedChrome
             where chrome.Pattern.IsMatch(page.Markup)
             select $"{page.Name} renders {chrome.What}")
            .OrderBy(offender => offender, StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            offenders.Length == 0,
            "LandingLayout owns the public surface's chrome (page-canon §8, #3612): the skip link, the "
            + "`.lp-nav` banner and the `#lp-main` landmark are rendered once by the layout, so every "
            + "public page inherits identity and a way home. A page re-authoring one of them is the "
            + $"parallel pattern the canon forbids. Offenders: {string.Join("; ", offenders)}.");
    }

    /// <summary>
    /// The control. The guard above passes when it inspects nothing — a moved directory, a renamed
    /// directive, a regex that stopped matching — and an absence assertion that never ran looks
    /// exactly like a clean one. So: assert the sweep still finds the funnel, and assert each
    /// chrome pattern still matches the markup it was written for, taken from the layout itself.
    /// </summary>
    [Fact]
    public void Guard_SeesTheSurfaceItPolices()
    {
        var pages = LandingLayoutPages().Select(page => page.Name).ToArray();

        Assert.Contains("Home.razor", pages);
        Assert.Contains("PractitionerDirectoryPage.razor", pages);
        Assert.Contains("PricingPage.razor", pages);

        var layout = File.ReadAllText(WebSources.Resolve(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Layout", "LandingLayout.razor")));

        foreach (var (what, pattern) in LayoutOwnedChrome)
            Assert.True(pattern.IsMatch(layout), $"The pattern for {what} no longer matches LandingLayout's own markup, so it would never flag a page either.");

        // And the negative case: a page-level <header> that is content, not chrome, must not be
        // swept up. LegalDocumentPage renders one for its title block and is not an offender.
        var legal = File.ReadAllText(WebSources.Resolve(Path.Combine(PagesDir, "Public", "LegalDocumentPage.razor")));
        Assert.Contains("<header", legal);
        Assert.DoesNotMatch(LayoutOwnedChrome[0].Pattern, legal);
    }

    private static IEnumerable<(string Name, string Markup)> LandingLayoutPages() =>
        WebSources
            .Enumerate(PagesDir, "*.razor", SearchOption.AllDirectories)
            .Select(file => (Name: Path.GetFileName(file), Markup: File.ReadAllText(file)))
            .Where(page => LandingLayout.IsMatch(page.Markup));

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
