using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Guard for #3423: the set of redirect-only <c>/admin/*</c> shells in <c>src/Web</c> must equal the set
/// declared in the E2E suite's <c>FoldedRoutes</c> map.
///
/// Epic #2473 folds each <c>/admin/*</c> list screen into a feed cell, leaving the route as a shell that
/// only redirects. When the CRM screen was folded, its E2E tests were not updated — and because
/// Playwright follows the redirect, they kept asserting the REPLACEMENT surface under the OLD name. That
/// is not a false green, but it is a lie in the label, and one of those tests
/// (<c>ClientSearchTests.ClientListPage_SearchInput_AcceptsText</c>) went further: it asserted a search
/// input that the fold had DELIBERATELY deleted, so it could only ever fail, and its failure message was
/// filed verbatim as bug #3397. A test that manufactures false bug reports is worse than one that
/// silently passes, because it spends someone's attention and produces confident, wrong writing.
///
/// This lives in the architecture suite rather than the E2E suite on purpose: the question "is this route
/// still a real screen?" is answered by reading files, with no browser and no database — and per #3394
/// the E2E suite runs in no gate at all, so a check placed there would report to nobody.
/// </summary>
public sealed class FoldedRouteDeclarationGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly string PagesRoot =
        Path.Combine(RepoRoot, "src", "Web", "FlowOS.Web", "Components", "Pages");

    private static readonly string FoldedRoutesFile = Path.Combine(
        RepoRoot, "tests", "UI", "FlowOS.UI.E2E.Tests", "Infrastructure", "FoldedRoutes.cs");

    /// <summary>
    /// Scoped to routes the E2E suite ACTUALLY names, and that scoping is the design.
    ///
    /// The first version of this guard demanded that every redirect-only shell in the app be declared, and
    /// reported 27 of them — correctly. FlowOS redirects far more than the #2473 folds: `/account/register`
    /// consolidates onto the unified auth screen, `/discover`, `/me/bookings` and a dozen others are their
    /// own consolidations. Requiring the E2E suite to enumerate all of them would be a standing chore over
    /// routes no test mentions, and a guard that demands work with no benefit is one that gets switched off.
    /// The hazard only exists where a test names a shell, so that is the whole set worth policing.
    /// </summary>
    [Fact]
    public void EveryShellTheE2ESuiteNames_IsDeclaredInTheFoldedRoutesMap()
    {
        var shells = DiscoverRedirectOnlyRoutes().ToHashSet(StringComparer.Ordinal);
        var declared = DeclaredRoutes().ToHashSet(StringComparer.Ordinal);

        var undeclared = RoutesReferencedByE2ETests()
            .Where(shells.Contains)
            .Where(route => !declared.Contains(route))
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            undeclared.Length == 0,
            "The E2E suite names these routes, and each is now a redirect-only shell — so a content "
            + "assertion written against them silently asserts the REPLACEMENT surface under the old name, "
            + "and the failure points at a 32-line shell instead of the surface that failed (#3423, epic "
            + "#2473). Declare each in tests/UI/FlowOS.UI.E2E.Tests/Infrastructure/FoldedRoutes.cs with the "
            + $"surface that replaced it, then point content assertions at that: {string.Join(", ", undeclared)}");
    }

    [Fact]
    public void FoldedRoutesMap_DeclaresNoRouteThatIsStillARealScreen()
    {
        var redirectOnly = DiscoverRedirectOnlyRoutes().ToHashSet(StringComparer.Ordinal);
        var allRoutes = DiscoverAllRoutes();

        var stale = DeclaredRoutes()
            .Where(route => !redirectOnly.Contains(route))
            .Select(route => allRoutes.Contains(route) ? $"{route} (now a real screen again)" : $"{route} (no such route)")
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            stale.Length == 0,
            "The E2E FoldedRoutes map declares routes that are no longer redirect-only shells — an unfolded "
            + "or deleted route left on the list sends content assertions to the wrong surface, which is the "
            + $"same defect in the other direction (#3423): {string.Join(", ", stale)}");
    }

    /// <summary>
    /// Routes the E2E suite CALLS rather than navigates to: minimal-API endpoints, which have no @page and are not a screen that can 404 under a locator.
    /// `/account/stand-session` is the verification stand's signed sign-in door (`VerificationStandEndpoints`, a POST; FlowOS#11048 — the help capture mints its session through it instead of typing a password).
    /// Each entry is an endpoint that exists, not a route someone forgot to declare: add one only for a call, never for a page.
    /// </summary>
    private static readonly HashSet<string> NonPageEndpoints = new(StringComparer.Ordinal) { "/account/stand-session" };

    private static readonly string E2ERoot = Path.Combine(RepoRoot, "tests", "UI", "FlowOS.UI.E2E.Tests");

    /// <summary>
    /// Route literals the E2E suite navigates to. `FoldedRoutes.cs` itself is skipped — it names every
    /// folded route by definition, and counting it would make the guard assert against its own answer.
    /// </summary>
    private static IEnumerable<string> RoutesReferencedByE2ETests()
    {
        var files = Directory.EnumerateFiles(E2ERoot, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => Path.GetFileName(f) != "FoldedRoutes.cs");

        // Matched anywhere in the text, NOT anchored to an opening quote. Most navigations are
        // interpolated — $"{_pw.BaseUrl}/admin/bookings/new" — so a quote-anchored pattern misses nearly
        // all of them. It missed `/admin/bookings/create` while I was writing this guard, and that route
        // is the one that does not exist.
        return files
            .SelectMany(f => Regex.Matches(StripComments(File.ReadAllText(f)), @"(?<route>/(?:admin|me|practitioner|account)/[A-Za-z0-9/_-]+)"))
            .Select(m => m.Groups["route"].Value.TrimEnd('/'))
            .Distinct(StringComparer.Ordinal);
    }

    /// <summary>
    /// The plainest rule of the three, and the one with a live finding: a route the E2E suite navigates to
    /// must exist. <c>ClientSearchTests</c> drove <c>/admin/bookings/create</c>, which has never been a
    /// route — the form is <c>/admin/bookings/new</c> — so its client-picker locator counted zero on a 404
    /// page, and that failure message became half of bug #3397.
    /// </summary>
    [Fact]
    public void EveryRouteTheE2ESuiteNavigatesTo_ResolvesToARealPage()
    {
        var routes = DiscoverAllRoutes();

        // A parameterised page (`/admin/crm/{ClientId:guid}`) is matched by its literal prefix, since the
        // suite substitutes a real id at run time.
        var prefixes = routes
            .Where(r => r.Contains('{', StringComparison.Ordinal))
            .Select(r => r[..r.IndexOf('{', StringComparison.Ordinal)].TrimEnd('/'))
            .ToArray();

        var missing = RoutesReferencedByE2ETests()
            .Where(route => !NonPageEndpoints.Contains(route))
            .Where(route => !routes.Contains(route))
            .Where(route => !prefixes.Any(p => p.Length > 0 && route.StartsWith(p, StringComparison.Ordinal)))
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            missing.Length == 0,
            "The E2E suite navigates to these routes and no @page declares them, so every locator on the "
            + "resulting 404 counts zero — which reads as «the control is absent» and gets filed as a bug "
            + $"(#3423, and #3397 was exactly that): {string.Join(", ", missing)}");
    }

    /// <summary>
    /// A comment is prose, not a navigation — and the comment explaining why a bad route was removed
    /// necessarily NAMES that route. Skipping this made the guard fail on its own fix: the deleted
    /// `/admin/bookings/create` lived on in the note recording its deletion. Exactly the trap
    /// NativeControlChromeGuardTests hit with Razor comments (#3389); the same guard-writing mistake twice
    /// in one day, which is why it is written down here rather than just fixed.
    /// </summary>
    private static string StripComments(string source) =>
        Regex.Replace(
            Regex.Replace(source, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline),
            @"^\s*//.*$", string.Empty, RegexOptions.Multiline);

    private static string[] DeclaredRoutes()
    {
        Assert.True(File.Exists(FoldedRoutesFile), $"FoldedRoutes.cs not found at {FoldedRoutesFile}");

        // Read the declaration as text rather than referencing the E2E project: the architecture suite
        // must not take a dependency on a Playwright-bearing project to answer a question about files.
        return Regex.Matches(File.ReadAllText(FoldedRoutesFile), @"new\(""(?<route>/[^""]+)""")
            .Select(m => m.Groups["route"].Value)
            .ToArray();
    }

    /// <summary>
    /// A redirect-only shell renders NOTHING: strip the comments and the `@code` block, and no markup is
    /// left — while the file does navigate away. Both halves matter. A page that merely calls NavigateTo
    /// somewhere (a form redirecting after save) still renders its own content and is not a shell.
    /// </summary>
    private static IEnumerable<string> DiscoverRedirectOnlyRoutes()
    {
        foreach (var (file, markup) in RazorPages())
        {
            if (!markup.Contains("NavigateTo", StringComparison.Ordinal))
                continue;

            var body = Regex.Replace(markup, @"@\*.*?\*@", string.Empty, RegexOptions.Singleline);
            body = StripCodeBlock(body);
            body = Regex.Replace(body, @"^\s*@(page|using|inject|attribute|layout|implements|inherits|rendermode|typeparam)\b.*$",
                string.Empty, RegexOptions.Multiline);

            if (Regex.IsMatch(body, @"<[A-Za-z]"))
                continue;

            foreach (var route in RoutesOf(markup))
                yield return route;

            _ = file;
        }
    }

    private static HashSet<string> DiscoverAllRoutes() =>
        RazorPages().SelectMany(p => RoutesOf(p.Markup)).ToHashSet(StringComparer.Ordinal);

    private static string[] RoutesOf(string markup) =>
        Regex.Matches(markup, @"@page\s+""(?<route>[^""]+)""")
            .Select(m => m.Groups["route"].Value)
            .ToArray();

    private static IEnumerable<(string File, string Markup)> RazorPages() =>
        Directory.EnumerateFiles(PagesRoot, "*.razor", SearchOption.AllDirectories)
            .Select(f => (f, File.ReadAllText(f)))
            .Where(x => x.Item2.Contains("@page", StringComparison.Ordinal));

    /// <summary>Brace-matched so a `@code` block containing braces is removed whole.</summary>
    private static string StripCodeBlock(string markup)
    {
        var start = markup.IndexOf("@code", StringComparison.Ordinal);
        if (start < 0)
            return markup;

        var open = markup.IndexOf('{', start);
        if (open < 0)
            return markup[..start];

        var depth = 0;
        for (var i = open; i < markup.Length; i++)
        {
            if (markup[i] == '{') depth++;
            else if (markup[i] == '}' && --depth == 0)
                return markup[..start] + markup[(i + 1)..];
        }

        return markup[..start];
    }

    private static string FindRepoRoot()
    {
        // Honour REPO_ROOT first: under the CI container's --artifacts-path the test binaries live
        // outside the source tree, so walking up from BaseDirectory can't find FlowOS.sln (#918).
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
