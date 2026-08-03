using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Guards page-canon §130/§137: the anonymous public funnel — the routes <c>/p</c>, <c>/s</c>,
/// <c>/pages</c> — is served on <c>LandingLayout</c>, never the authenticated
/// <c>MainLayout</c> shell. A public page that omits <c>@layout LandingLayout</c> (and so falls
/// back to MainLayout) fails here. The teeth behind the canon-alignment reconcile.
/// </summary>
public sealed class PublicFunnelLandingLayoutGuardTests
{
    private static readonly string PublicPagesDir = Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Public");

    // Public funnel routes (page-canon §130). Error/utility pages under Pages/Public are out of scope.
    //
    // Two shapes, not one: the funnel prefixes are always followed by a segment separator, but the
    // legal routes (#3540) are bare top-level paths — `/privacy`, `/terms` — so the original
    // `"/(p|s|pages)/"` pattern does not match them and never would. Adding a route the guard silently
    // ignores is how a guard becomes decorative.
    private static readonly Regex FunnelRoute =
        new(@"@page\s+""/((p|s|pages)/|(privacy|terms)"")", RegexOptions.Compiled);

    private static readonly Regex LandingLayout =
        new(@"@layout\s+LandingLayout\b", RegexOptions.Compiled);

    [Fact]
    public void PublicFunnelPages_AreServedOnLandingLayout()
    {
        var offenders = Directory
            .EnumerateFiles(PublicPagesDir, "*.razor", SearchOption.AllDirectories)
            .Where(file =>
            {
                var markup = File.ReadAllText(file);
                return FunnelRoute.IsMatch(markup) && !LandingLayout.IsMatch(markup);
            })
            .Select(Path.GetFileName)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            offenders.Length == 0,
            "Anonymous public funnel pages (/p · /s · /pages · /privacy · /terms) must declare `@layout LandingLayout` "
            + "(page-canon §130/§137) — otherwise they fall back to the authenticated MainLayout shell. "
            + $"Offenders: {string.Join(", ", offenders)}.");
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
