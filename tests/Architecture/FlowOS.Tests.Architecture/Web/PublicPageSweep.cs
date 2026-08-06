using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// The instrument two guards share: which anonymous, routable pages exist, read from the filesystem.
/// </summary>
/// <remarks>
/// <para>
/// It lives here because it was written twice — once for the discovery-graph guard (#3720) and again for
/// the sitemap guard (#3726) — and a duplicated instrument is worse than a duplicated rule. Each guard
/// carries a control asserting "the sweep still sees the surface"; with two copies, each control only
/// vouched for its own, so a moved directory or a renamed attribute could blind one guard while the
/// other stayed green and reassuring.
/// </para>
/// <para>
/// A page is reported once per <c>@page</c> route, not once per file: <c>LegalDocumentPage.razor</c>
/// serves both <c>/privacy</c> and <c>/terms</c>, and a guard keyed on the file name cannot tell whether
/// a decision was recorded about the second one — nor notice a third route added to a file it already
/// considers classified.
/// </para>
/// </remarks>
internal static class PublicPageSweep
{
    private static readonly Regex AllowAnonymous = new(@"@attribute\s+\[AllowAnonymous\]", RegexOptions.Compiled);
    private static readonly Regex PageRoute = new(@"@page\s+""(?<route>[^""]+)""", RegexOptions.Compiled);

    internal static string PagesRoot => Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages");

    internal static string StorefrontRoot => Path.Combine(PagesRoot, "Public");

    /// <summary>Every (file, route) pair under <paramref name="root"/> that is routable and anonymous.</summary>
    internal static IReadOnlyList<(string File, string Route)> AnonymousRoutes(string root) =>
        Directory
            .EnumerateFiles(root, "*.razor", SearchOption.AllDirectories)
            .Select(file => (Name: Path.GetFileName(file), Markup: File.ReadAllText(file)))
            .Where(page => AllowAnonymous.IsMatch(page.Markup))
            .SelectMany(page => PageRoute
                .Matches(page.Markup)
                .Select(match => (File: page.Name, Route: match.Groups["route"].Value)))
            .OrderBy(page => page.Route, StringComparer.Ordinal)
            .ToList();

    /// <summary>The distinct file names of anonymous routable pages under <paramref name="root"/>.</summary>
    internal static IReadOnlyList<string> AnonymousPageFiles(string root) =>
        AnonymousRoutes(root)
            .Select(page => page.File)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();

    internal static string FindRepoRoot()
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
