using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Guards the rule stated in <c>SEO/SitemapPolicy.cs</c> (#5635): every route that answers 200 to an
/// anonymous visitor is advertised in <c>/sitemap.xml</c>, unless it is written down as a deliberate
/// exclusion with a reason.
/// </summary>
/// <remarks>
/// <para>
/// This exists because the alternative failure is silent. Measured on production 2026-09-14,
/// <c>/bring-flowos</c>, <c>/feedback</c> and <c>/data-deletion</c> all answered 200 and none was in
/// the sitemap — and there was no way to tell that from a deliberate choice to leave a form page out,
/// because nothing had ever recorded what the criterion was. An omission and a decision looked
/// identical, which is the state in which a rule stops existing.
/// </para>
/// <para>
/// The guard reads the ROUTES out of the page files rather than a list of names, for the reason
/// <c>PublicFunnelLandingLayoutGuardTests</c> gives about itself: a guard that enumerates its own
/// members can only confirm what its author already knew, and the next public page is by definition
/// one its author did not know about.
/// </para>
/// <para>
/// Scope: <b>static</b> routes — those with no <c>{parameter}</c> segment. A parameterised route
/// advertises one URL per real entity and is emitted by enumeration in <c>SitemapEndpoints</c>
/// against the same visibility predicate as the page itself; those templates are checked separately
/// below, against <c>DeliberatelyExcludedRouteTemplates</c>, so a new <c>/s/{Slug}/…</c> page also
/// cannot ship undecided.
/// </para>
/// </remarks>
public sealed class SitemapCoverageGuardTests
{
    private static readonly string PublicPagesDir = Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Public");

    private static readonly string SeoDir = Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web", "SEO");

    private static readonly Regex AllowAnonymous =
        new(@"@attribute\s+\[AllowAnonymous\]", RegexOptions.Compiled);

    private static readonly Regex PageRoute =
        new(@"@page\s+""(?<route>[^""]+)""", RegexOptions.Compiled);

    /// <summary>
    /// The landing page is the one anonymous public route that does not live under
    /// <c>Components/Pages/Public/</c> — it is <c>Home.razor</c>, at the root. Named explicitly
    /// because the directory sweep genuinely cannot see it, not because naming members is acceptable.
    /// </summary>
    private const string LandingRoute = "/";

    [Fact]
    public void EveryAnonymousStaticRoute_IsAdvertisedOrDeliberatelyExcluded()
    {
        var advertised = ReadStringListFromPolicy("AdvertisedStaticRoutes");
        var excluded = ReadKeysFromPolicyDictionary("DeliberatelyExcludedStaticRoutes");

        var undecided = AnonymousStaticRoutes()
            .Where(route => !advertised.Contains(route) && !excluded.Contains(route))
            .OrderBy(route => route, StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            undecided.Length == 0,
            "These routes answer 200 to an anonymous visitor but appear neither in "
            + "SitemapPolicy.AdvertisedStaticRoutes nor in SitemapPolicy.DeliberatelyExcludedStaticRoutes. "
            + "A public page must not ship without a sitemap decision — add it to the advertised list, or "
            + "write down why it is excluded (#5635). "
            + $"Undecided: {string.Join(", ", undecided)}.");
    }

    /// <summary>
    /// The mirror: a route advertised in the policy must still exist. A sitemap entry for a route
    /// nobody serves is a soft-404 recommendation, which <c>SitemapEndpoints</c>' own remarks call
    /// out as worse than an omission because the crawler indexes it as a real page.
    /// </summary>
    [Fact]
    public void EveryAdvertisedStaticRoute_StillExists()
    {
        var live = AnonymousStaticRoutes().ToHashSet(StringComparer.Ordinal);

        var vanished = ReadStringListFromPolicy("AdvertisedStaticRoutes")
            .Where(route => !live.Contains(route))
            .OrderBy(route => route, StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            vanished.Length == 0,
            "SitemapPolicy advertises routes that no anonymous page serves any more. A sitemap entry "
            + "for a route that does not exist recommends a soft-404 to every crawler that reads it. "
            + $"Remove them from AdvertisedStaticRoutes: {string.Join(", ", vanished)}.");
    }

    /// <summary>
    /// The same decision gate for parameterised routes: a new <c>/s/{Slug}/…</c> or <c>/p/{Slug}/…</c>
    /// page is either enumerated by <c>SitemapEndpoints</c> or written down as excluded.
    /// </summary>
    [Fact]
    public void EveryAnonymousRouteTemplate_IsEnumeratedOrDeliberatelyExcluded()
    {
        var excluded = ReadKeysFromPolicyDictionary("DeliberatelyExcludedRouteTemplates");
        var handler = File.ReadAllText(Path.Combine(SeoDir, "SitemapEndpoints.cs"));

        var undecided = AnonymousRoutes()
            .Where(IsParameterised)
            .Where(route => !excluded.Contains(route))
            .Where(route => !HandlerEmits(handler, route))
            .OrderBy(route => route, StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            undecided.Length == 0,
            "These anonymous route TEMPLATES are neither emitted by SitemapEndpoints nor listed in "
            + "SitemapPolicy.DeliberatelyExcludedRouteTemplates. Enumerate them against the same "
            + "visibility predicate the page itself uses, or record why they stay out (#5635). "
            + $"Undecided: {string.Join(", ", undecided)}.");
    }

    /// <summary>
    /// The control. Every assertion above passes when the sweep finds nothing at all — a moved
    /// directory, a renamed attribute, a regex that stopped matching — and "no undecided routes" is
    /// exactly what an instrument that cannot see anything reports. This asserts the guard can still
    /// see the surface it polices, including one route from each of the three verdicts it issues, so
    /// it has demonstrably been able to say "no".
    /// </summary>
    [Fact]
    public void Guard_SeesTheSurfaceItPolices()
    {
        var staticRoutes = AnonymousStaticRoutes().ToArray();
        var templates = AnonymousRoutes().Where(IsParameterised).ToArray();

        Assert.Contains("/pricing", staticRoutes);
        Assert.Contains("/feedback", staticRoutes);
        Assert.Contains("/bring-flowos", staticRoutes);
        Assert.Contains("/data-deletion", staticRoutes);
        Assert.Contains(LandingRoute, staticRoutes);
        Assert.Contains("/s/{Slug}/book/{SlotId:guid}", templates);
        Assert.Contains("/p/{Slug}", templates);

        // …and that the policy file it reads is really being parsed, rather than silently yielding
        // empty sets that would make every assertion above vacuously true.
        Assert.NotEmpty(ReadStringListFromPolicy("AdvertisedStaticRoutes"));
        Assert.NotEmpty(ReadKeysFromPolicyDictionary("DeliberatelyExcludedStaticRoutes"));
        Assert.NotEmpty(ReadKeysFromPolicyDictionary("DeliberatelyExcludedRouteTemplates"));
    }

    /// <summary>
    /// An exclusion is a decision, and a decision about a page nobody serves is not one. This catches
    /// the reverse drift: a page deleted while its reason stayed behind, reading to the next author
    /// as a rule that still applies.
    /// </summary>
    [Fact]
    public void EveryDeliberateExclusion_NamesARouteThatExists()
    {
        var live = AnonymousRoutes().ToHashSet(StringComparer.Ordinal);

        // /discover is the one excluded route outside Components/Pages/Public, so the sweep above
        // cannot see it; its existence is checked against its own file.
        if (File.Exists(Path.Combine(
                FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "DiscoverPage.razor")))
            live.Add("/discover");

        var stale = ReadKeysFromPolicyDictionary("DeliberatelyExcludedStaticRoutes")
            .Concat(ReadKeysFromPolicyDictionary("DeliberatelyExcludedRouteTemplates"))
            .Where(route => !live.Contains(route))
            .OrderBy(route => route, StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            stale.Length == 0,
            "SitemapPolicy records a deliberate exclusion for a route that no longer exists. A reason "
            + "outliving its page reads as a rule and is not one — delete the row with the page. "
            + $"Stale: {string.Join(", ", stale)}.");
    }

    private static bool IsParameterised(string route) => route.Contains('{', StringComparison.Ordinal);

    /// <summary>
    /// Whether the handler emits this template. Matched on the route's literal segments rather than on
    /// the template text, because the handler writes interpolated paths (<c>$"/s/{slug}/classes"</c>)
    /// whose parameter names are the C# locals, not the Blazor route parameters.
    /// </summary>
    private static bool HandlerEmits(string handler, string template)
    {
        var literals = template
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Where(segment => !segment.StartsWith('{'))
            .ToArray();

        if (literals.Length == 0)
            return false;

        // Every literal segment of the template must appear in one emitted path in the handler. The
        // emitted paths are the only `$"/…"` strings in the file.
        return Regex.Matches(handler, @"\$""(?<path>/[^""]*)""")
            .Select(match => match.Groups["path"].Value)
            .Any(path =>
            {
                var emitted = path.Split('/', StringSplitOptions.RemoveEmptyEntries)
                    .Where(segment => !segment.StartsWith('{'))
                    .ToArray();
                return emitted.Length == literals.Length
                    && emitted.Zip(literals).All(pair => pair.First == pair.Second);
            });
    }

    private static IEnumerable<string> AnonymousStaticRoutes() =>
        AnonymousRoutes().Where(route => !IsParameterised(route));

    private static IEnumerable<string> AnonymousRoutes()
    {
        yield return LandingRoute;

        foreach (var file in Directory.EnumerateFiles(PublicPagesDir, "*.razor"))
        {
            var markup = File.ReadAllText(file);
            if (!AllowAnonymous.IsMatch(markup))
                continue;

            foreach (Match match in PageRoute.Matches(markup))
                yield return match.Groups["route"].Value;
        }
    }

    // The policy is read as TEXT rather than by referencing the type, because SitemapPolicy is
    // `internal` to the Web assembly and this project does not (and should not) hold InternalsVisibleTo
    // for it. Parsing the two collection literals is enough to compare them against the routing table,
    // and the control test above asserts the parse actually produced something.
    private static HashSet<string> ReadStringListFromPolicy(string memberName)
    {
        var policy = File.ReadAllText(Path.Combine(SeoDir, "SitemapPolicy.cs"));
        var body = SliceMember(policy, memberName, '[', ']');
        return Regex.Matches(body, @"""(?<value>[^""]+)""")
            .Select(match => match.Groups["value"].Value)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static HashSet<string> ReadKeysFromPolicyDictionary(string memberName)
    {
        var policy = File.ReadAllText(Path.Combine(SeoDir, "SitemapPolicy.cs"));
        var body = SliceMember(policy, memberName, '{', '}');
        return Regex.Matches(body, @"\[""(?<key>[^""]+)""\]\s*=")
            .Select(match => match.Groups["key"].Value)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static string SliceMember(string source, string memberName, char open, char close)
    {
        // Anchored on the DECLARATION (`Name =`), not on the first mention. The first mention is a
        // `<see cref="…"/>` in the class remarks, and those remarks contain `/s/{slug}` — so anchoring
        // on the name sliced `{slug}` and returned a body with no entries in it. That parsed cleanly
        // and reported an empty exclusion list, which would have made two of the assertions above
        // vacuously true; the control test is what caught it.
        var match = Regex.Match(source, $@"\b{Regex.Escape(memberName)}\s*=");
        Assert.True(match.Success, $"SitemapPolicy no longer declares {memberName} — this guard is reading a file it no longer understands.");
        var declaration = match.Index;

        var start = source.IndexOf(open, declaration);
        Assert.True(start >= 0, $"Could not find the opening '{open}' of {memberName}.");

        var depth = 0;
        for (var i = start; i < source.Length; i++)
        {
            if (source[i] == open) depth++;
            else if (source[i] == close && --depth == 0)
                return source[start..(i + 1)];
        }

        Assert.Fail($"Unbalanced '{open}' … '{close}' while reading {memberName}.");
        return string.Empty;
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;

        Assert.NotNull(dir);
        return dir!.FullName;
    }
}
