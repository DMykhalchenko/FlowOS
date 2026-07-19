using System.Text.Json;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #3057 — the expiry date on a security suppression.
///
/// <c>Directory.Build.props</c> suppresses the NuGet audit for AngleSharp CVE-2026-54570 because our only
/// AngleSharp is transitive through HtmlSanitizer, which pins <c>AngleSharp (= 0.17.1)</c> exactly and
/// does not compile against 1.5.0. That reasoning is sound today and expires the moment HtmlSanitizer
/// ships a build carrying a patched AngleSharp.
///
/// A suppression with no expiry is how a temporary exception becomes permanent: nobody re-reads a comment
/// that has stopped failing anything, and the day the fix becomes available is precisely the day nobody is
/// looking. So the condition is asserted rather than trusted — when the resolved AngleSharp moves off
/// 0.17.x, this fails and says what to delete.
/// </summary>
public sealed class AngleSharpAdvisorySuppressionTests
{
    private const string SuppressedAdvisory = "GHSA-pgww-w46g-26qg";

    [Fact]
    public void TheSuppressionIsStillTheOnlyOption_OrItMustGo()
    {
        var root = FindRepoRoot();
        var props = File.ReadAllText(Path.Combine(root, "Directory.Build.props"));

        if (!props.Contains(SuppressedAdvisory, StringComparison.Ordinal))
            return; // already removed — nothing to keep honest

        var resolved = ResolvedAngleSharpVersion(root);
        Assert.False(string.IsNullOrEmpty(resolved),
            "Could not read the resolved AngleSharp version from FlowOS.Web's project.assets.json. This " +
            "check cannot verify the suppression's premise, and a check that silently passes when it " +
            "cannot check is worse than none — restore FlowOS.Web and run again.");

        Assert.True(resolved!.StartsWith("0.17.", StringComparison.Ordinal),
            $"AngleSharp now resolves to {resolved}, not 0.17.x. The reason Directory.Build.props " +
            $"suppresses {SuppressedAdvisory} was that HtmlSanitizer pinned us to a vulnerable 0.17.1 and " +
            "1.5.0 would not compile (CS0012 on IMarkupFormatter). That is no longer true, so the " +
            "suppression is now hiding a real audit result: DELETE the NuGetAuditSuppress item in " +
            "Directory.Build.props, and delete this test with it.");
    }

    private static string? ResolvedAngleSharpVersion(string root)
    {
        var assets = Path.Combine(root, "src", "Web", "FlowOS.Web", "obj", "project.assets.json");
        if (!File.Exists(assets))
            return null;

        using var doc = JsonDocument.Parse(File.ReadAllText(assets));
        if (!doc.RootElement.TryGetProperty("libraries", out var libraries))
            return null;

        foreach (var library in libraries.EnumerateObject())
        {
            // Keys are "Name/Version"; match the package itself, never AngleSharp.Css or .Diffing.
            var slash = library.Name.IndexOf('/');
            if (slash > 0 && library.Name.AsSpan(0, slash).SequenceEqual("AngleSharp"))
                return library.Name[(slash + 1)..];
        }

        return null;
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;

        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
