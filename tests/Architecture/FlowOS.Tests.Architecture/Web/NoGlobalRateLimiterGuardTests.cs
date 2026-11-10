// SPDX-License-Identifier: Apache-2.0
using Xunit;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #9980 — a search crawler reads the sitemap's pages in one go, so the application must not throttle public HTML. Its rate limits are NAMED policies attached to endpoint groups (the <c>/public</c> API, forms, OTP, geo);
/// a <c>GlobalLimiter</c> would throttle every request including the pages and the sitemap, and would do it silently, a 429 a crawler reads as «this site is unreliable».
/// </summary>
public sealed class NoGlobalRateLimiterGuardTests
{
    [Fact]
    public void TheApplicationSetsNoGlobalRateLimiter()
    {
        var root = FindRepoRoot();
        var offenders = Directory.EnumerateFiles(Path.Combine(root, "src/Web"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Replace('\\', '/').Contains("/obj/", StringComparison.Ordinal) && !f.Replace('\\', '/').Contains("/bin/", StringComparison.Ordinal))
            .Where(f => File.ReadAllText(f).Contains("GlobalLimiter", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(root, f).Replace('\\', '/'))
            .ToList();

        Assert.True(offenders.Count == 0, "A GlobalLimiter throttles public pages and the sitemap for a crawler (#9980). Attach a named policy to the endpoint group that needs it instead:\n" + string.Join("\n", offenders));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
