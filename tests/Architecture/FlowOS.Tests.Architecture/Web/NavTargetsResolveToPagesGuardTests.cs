using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Regression guard for #795: every sidebar navigation entry in MainLayout must point to a route
/// that an existing Blazor <c>@page</c> serves. The "Settings" entry linked to /admin/settings,
/// which had no page, so it routed to /error/404 (a dead nav link). This test fails if any nav
/// target lacks a matching page.
/// </summary>
public sealed class NavTargetsResolveToPagesGuardTests
{
    private static readonly string WebRoot =
        Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");

    private static readonly string MainLayout =
        Path.Combine(WebRoot, "Components", "Layout", "MainLayout.razor");

    // Matches internal href attributes: href="/some/path" — covers both the old NavItem record
    // syntax and the current <a href="..."> HTML syntax used in MainLayout after the nav refactor.
    private static readonly Regex NavItem =
        new(@"href\s*=\s*""(/[^""?#]*)", RegexOptions.Compiled);

    private static readonly Regex PageDirective =
        new(@"@page\s+""([^""]+)""", RegexOptions.Compiled);

    [Fact]
    public void EverySidebarNavTarget_HasABackingPage()
    {
        var pageRoutes = PageRoutes();

        var navTargets = NavItem.Matches(File.ReadAllText(MainLayout))
            .Select(m => Normalize(m.Groups[1].Value))
            .Distinct()
            .ToArray();

        Assert.NotEmpty(navTargets); // guard the guard: ensure the regex still matches the nav list

        var dead = navTargets.Where(t => !pageRoutes.Contains(t)).OrderBy(x => x).ToArray();

        Assert.True(
            dead.Length == 0,
            "Every sidebar nav entry must resolve to an existing Blazor @page (no 404 dead links — " +
            $"#795). Targets without a backing page:{Environment.NewLine}{string.Join(Environment.NewLine, dead)}");
    }

    private static HashSet<string> PageRoutes()
    {
        var routes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(WebRoot, "*.razor", SearchOption.AllDirectories))
            foreach (Match m in PageDirective.Matches(File.ReadAllText(file)))
                routes.Add(Normalize(m.Groups[1].Value));
        return routes;
    }

    private static string Normalize(string route)
    {
        if (string.IsNullOrEmpty(route))
            return "/";
        var trimmed = route.TrimEnd('/');
        return trimmed.Length == 0 ? "/" : trimmed;
    }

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
