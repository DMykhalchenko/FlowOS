// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// An in-app link to a route that only redirects costs a person one extra hop (#13081): the browser asks for the old
/// address, the page answers with <c>NavigateTo(…, replace: true)</c>, and the final screen opens one request later.
/// The route stays for old letters, pushes and bookmarks (sunset: route-registry-sunset.tsv); the app itself must point
/// at the final address.
///
/// <c>Baselines/redirect-route-links.txt</c> lists the places that still point at a redirect, per file. It only
/// shrinks: a new link to a redirect fails, a removed one asks for the baseline to be lowered. The redirect list below
/// is checked against the code (every entry is an <c>@page</c> that navigates away), so it cannot rot unnoticed.
///
/// Five routes the registry calls redirects are real pages and are NOT in the list: <c>/admin/content</c>,
/// <c>/practitioner/content</c>, <c>/admin/shop/products</c>, <c>/admin/memberships/plans</c>,
/// <c>/me/settings/disciplines</c> (each renders a body). <c>/practitioner/profile/edit</c> (a real editor) and
/// <c>/admin/gamification</c> (a real page, redirecting only while <c>GamificationOwnerRules</c> is off, and its menu row
/// is shown only while it is on) redirect only some callers, so they are not here either.
/// </summary>
public sealed class RedirectRouteLinkRatchetGuardTests
{
    private static readonly string Root = FindRepoRoot();

    private static readonly string WebRoot = Path.Combine(Root, "src", "Web", "FlowOS.Web");

    private static readonly string[] RedirectRoutes =
    [
        "/admin", "/admin/attendance", "/admin/bookings", "/admin/bookings/waitlist", "/admin/crm",
        "/admin/memberships", "/admin/notifications", "/admin/payments",
        "/admin/practitioners", "/admin/schedule", "/admin/settings", "/admin/settings/disciplines",
        "/admin/settings/messenger", "/admin/settings/studio", "/admin/settings/telegram", "/admin/shop/orders",
        "/discover", "/me/bookings", "/me/history", "/me/membership", "/me/profile", "/me/settings",
        "/me/settings/profile", "/practitioner/calendar", "/practitioner/host-leases",
        "/practitioner/media-library", "/practitioner/payments", "/practitioner/settings",
        "/practitioner/settings/disciplines", "/practitioner/spaces", "/practitioner/trust",
    ];

    // These read the REQUESTED path to decide something (the redirect table itself, the suspension block list, the
    // sitemap, the dock target of the page being shown, the table of which settings tree a path belongs to); they do not send a person anywhere.
    private static readonly HashSet<string> MatchesTheRequestedPath = new(StringComparer.Ordinal)
    {
        "Components/Pages/Settings/LegacySettingsRoutes.razor",
        "Middleware/TenantSuspensionMiddleware.cs",
        "SEO/SitemapPolicy.cs",
        "../FlowOS.Web.UI/Feed/DockPageActionTargets.cs",
        "../FlowOS.Web.UI/Settings/SettingsRouteTable.cs",
    };

    private static readonly Regex LineComment = new(@"(?<![:""'])//.*$", RegexOptions.Compiled);

    [Fact]
    public void InAppLinksToARedirect_NeverRiseAboveBaseline()
    {
        var baseline = LoadBaseline();
        var actual = CurrentLinks();

        var rose = actual
            .Where(kv => kv.Value > baseline.GetValueOrDefault(kv.Key))
            .Select(kv => $"{kv.Key}: {baseline.GetValueOrDefault(kv.Key)} -> {kv.Value}")
            .ToList();

        var fell = baseline
            .Where(kv => actual.GetValueOrDefault(kv.Key) < kv.Value)
            .Select(kv => $"{kv.Key}: {kv.Value} -> {actual.GetValueOrDefault(kv.Key)}")
            .ToList();

        Assert.True(
            rose.Count == 0,
            "A link or NavigateTo points at a route that only redirects, so the person takes an extra hop. Point it at the "
            + "final address (the target of that page's NavigateTo); the baseline only shrinks:"
            + $"{Environment.NewLine}{string.Join(Environment.NewLine, rose)}");

        Assert.True(
            fell.Count == 0,
            "Links to redirects were removed — good; lower Baselines/redirect-route-links.txt to the current counts "
            + $"(delete the line at zero):{Environment.NewLine}{string.Join(Environment.NewLine, fell)}");
    }

    [Fact]
    public void EveryListedRedirect_IsAPageThatNavigatesAway()
    {
        foreach (var route in RedirectRoutes)
        {
            var pages = PageFilesFor(route).ToList();
            Assert.True(pages.Count > 0, $"{route} is listed as a redirect but no @page declares it.");
            Assert.True(
                pages.Any(f => Regex.IsMatch(File.ReadAllText(f), @"NavigateTo\(|<RedirectTo|Results\.Redirect")),
                $"{route} is listed as a redirect but its page does not navigate away — remove it from RedirectRoutes.");
        }
    }

    [Fact]
    public void TheScan_FindsEveryPlaceTheBaselineNames()
    {
        var baseline = LoadBaseline();
        var actual = CurrentLinks();

        Assert.All(baseline.Keys, k => Assert.True(File.Exists(Path.Combine(WebRoot, k.Replace('/', Path.DirectorySeparatorChar))), $"{k} is in the baseline but is not a file"));
        Assert.Equal(baseline.Sum(kv => kv.Value), actual.Sum(kv => kv.Value));
    }

    [Fact]
    public void ALinkToARedirect_IsFound_AndACommentOrAnAtPageLineIsNot()
    {
        var route = "/admin/schedule";
        Assert.Equal(1, CountLinks("""Navigation.NavigateTo("/admin/schedule");""", route, selfRoute: null));
        Assert.Equal(1, CountLinks("""<a href="/admin/schedule?x=1">""", route, selfRoute: null));
        Assert.Equal(0, CountLinks("""@page "/admin/schedule" """, route, selfRoute: null));
        Assert.Equal(0, CountLinks("""// see "/admin/schedule" """, route, selfRoute: null));
        Assert.Equal(0, CountLinks("""<a href="/admin/schedule/new">""", route, selfRoute: null));
        Assert.Equal(0, CountLinks("""Navigation.NavigateTo("/admin/schedule");""", route, selfRoute: route));
    }

    private static SortedDictionary<string, int> CurrentLinks()
    {
        var result = new SortedDictionary<string, int>(StringComparer.Ordinal);

        foreach (var file in WebSources.Enumerate(WebRoot, "*.*", SearchOption.AllDirectories)
                     .Where(f => (f.EndsWith(".razor", StringComparison.Ordinal) || f.EndsWith(".cs", StringComparison.Ordinal))
                                 && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                                 && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)))
        {
            var rel = Path.GetRelativePath(WebRoot, file).Replace('\\', '/');
            if (MatchesTheRequestedPath.Contains(rel))
            {
                continue;
            }

            var text = File.ReadAllText(file);
            var count = 0;
            foreach (var route in RedirectRoutes)
            {
                var self = text.Contains($"@page \"{route}\"", StringComparison.Ordinal) ? route : null;
                count += CountLinks(text, route, self);
            }

            if (count > 0)
            {
                result[rel] = count;
            }
        }

        return result;
    }

    private static int CountLinks(string text, string route, string? selfRoute)
    {
        if (selfRoute == route)
        {
            return 0;
        }

        var link = new Regex($@"[""'=(]{Regex.Escape(route)}(?=[""'?#)&]|$)", RegexOptions.Multiline);
        var count = 0;
        foreach (var raw in text.Split('\n'))
        {
            var line = LineComment.Replace(raw, string.Empty);
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith("@page", StringComparison.Ordinal) || trimmed.StartsWith("@*", StringComparison.Ordinal)
                || trimmed.StartsWith('*'))
            {
                continue;
            }

            count += link.Matches(line).Count;
        }

        return count;
    }

    private static IEnumerable<string> PageFilesFor(string route) =>
        WebSources.Enumerate(WebRoot, "*.razor", SearchOption.AllDirectories)
            .Where(f => File.ReadAllText(f).Contains($"@page \"{route}\"", StringComparison.Ordinal));

    private static Dictionary<string, int> LoadBaseline()
    {
        var path = Path.Combine(Root, "tests", "Architecture", "FlowOS.Tests.Architecture", "Web", "Baselines", "redirect-route-links.txt");
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var line in File.ReadAllLines(path).Where(l => l.Length > 0 && !l.StartsWith('#')))
        {
            var parts = line.Split('\t');
            result[parts[0]] = int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
        }

        return result;
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Repository root (AGENTS.md) not found.");
    }
}
