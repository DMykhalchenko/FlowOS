using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Regression guard for #790: a Blazor <c>@page</c> route and a minimal-API <c>MapGet</c>
/// registered at the same path both match a GET request, so ASP.NET throws
/// <c>AmbiguousMatchException</c> and the page returns HTTP 500. The practitioner pages
/// (<c>/practitioner/profile|trust|collaborations</c>) and Content Hub (<c>/admin/content</c>)
/// each shipped with a same-path JSON endpoint; those endpoints were moved under <c>/api/*</c>.
/// This test fails if any minimal-API GET path is ever registered at a Blazor page route again.
/// </summary>
public sealed class PageRouteEndpointCollisionGuardTests
{
    private static readonly string WebRoot =
        Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");

    private static readonly Regex PageDirective =
        new(@"@page\s+""([^""]+)""", RegexOptions.Compiled);

    private static readonly Regex GroupAssignment =
        new(@"var\s+(\w+)\s*=\s*\w+\.MapGroup\(\s*""([^""]+)""", RegexOptions.Compiled);

    private static readonly Regex GetRegistration =
        new(@"(\w+)\.MapGet\(\s*""([^""]+)""", RegexOptions.Compiled);

    [Fact]
    public void NoMinimalApiGet_SharesAPath_WithABlazorPageRoute()
    {
        var pageRoutes = PageRoutes();
        var collisions = ApiGetPaths()
            .Where(api => pageRoutes.Contains(api.Path))
            .Select(api => $"{api.Path}  (GET in {api.File})")
            .OrderBy(x => x)
            .ToArray();

        Assert.True(
            collisions.Length == 0,
            "A minimal-API GET endpoint is registered at a Blazor @page route — a GET request " +
            "matches both and raises AmbiguousMatchException (HTTP 500). Move the JSON endpoint " +
            $"under /api/* (see #790). Collisions:{Environment.NewLine}{string.Join(Environment.NewLine, collisions)}");
    }

    private static HashSet<string> PageRoutes()
    {
        var routes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(WebRoot, "*.razor", SearchOption.AllDirectories))
            foreach (Match m in PageDirective.Matches(File.ReadAllText(file)))
                routes.Add(Normalize(m.Groups[1].Value));
        return routes;
    }

    private static IEnumerable<(string Path, string File)> ApiGetPaths()
    {
        foreach (var file in Directory.EnumerateFiles(WebRoot, "*Endpoints.cs", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);

            var groupBase = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (Match m in GroupAssignment.Matches(text))
                groupBase[m.Groups[1].Value] = m.Groups[2].Value;

            var relative = Path.GetRelativePath(FindRepoRoot(), file).Replace('\\', '/');
            foreach (Match m in GetRegistration.Matches(text))
            {
                var receiver = m.Groups[1].Value;
                var rel = m.Groups[2].Value;
                var basePath = groupBase.TryGetValue(receiver, out var b) ? b : string.Empty;
                yield return (Normalize(Combine(basePath, rel)), relative);
            }
        }
    }

    private static string Combine(string basePath, string relative)
    {
        var combined = $"{basePath.TrimEnd('/')}/{relative.TrimStart('/')}";
        return Normalize(combined);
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
