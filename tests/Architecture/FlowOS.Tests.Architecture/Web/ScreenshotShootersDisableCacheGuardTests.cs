namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Guards #3013: every raw-CDP shooter must disable the browser cache before it navigates.
///
/// <para>
/// The headless-Chrome container is deliberately reused across runs, so it outlives dev-server
/// rebuilds and keeps serving <c>FlowOS.Web.styles.css</c> from its HTTP cache. A brand-new
/// <c>.razor.css</c> rule then appears <b>not to work at all</b> — while the server is serving it
/// correctly. Hit live on #2944, where a correct <c>::deep</c> override read as broken for the better
/// part of an hour.
/// </para>
/// <para>
/// The asymmetry is what makes it worth a guard: the failure is convincing in <b>both</b> directions.
/// It looks exactly like CSS that does not apply, so the reflex is to rewrite working code chasing a
/// phantom; and it equally lets you screenshot a change that never applied and call it verified. A
/// verification tool that reads a cache can certify the wrong bytes, which is worse than no tool.
/// </para>
/// <para>
/// Proven rather than assumed before this guard was written: with the server serving
/// <c>--tg-bg: #ff0000</c>, the same page in the same container reported the OLD
/// <c>rgb(242, 237, 227)</c> with caching on and the new <c>rgb(255, 0, 0)</c> with caching off —
/// the flag was the only variable.
/// </para>
/// </summary>
public sealed class ScreenshotShootersDisableCacheGuardTests
{
    [Theory]
    [InlineData("cdpshot.js")]
    [InlineData("shot-all.js")]
    [InlineData("claims.js")]
    public void Shooter_DisablesTheBrowserCache(string shooter)
    {
        var path = Path.Combine(FindRepoRoot(), ".claude", "skills", "verify", shooter);
        Assert.True(File.Exists(path), $"{shooter} is missing — the verify skill's shooters moved without this guard following.");

        var source = File.ReadAllText(path);

        Assert.True(
            source.Contains("Network.setCacheDisabled", StringComparison.Ordinal),
            $"{shooter} no longer disables the browser cache, so it can photograph a STALE stylesheet " +
            $"after a rebuild — a screenshot that certifies the wrong bytes (#3013, hit live on #2944).");

        // setCacheDisabled is a Network-domain command and is silently ignored unless the domain is
        // enabled — which would leave the guard above passing while the cache stayed on.
        Assert.True(
            source.Contains("Network.enable", StringComparison.Ordinal),
            $"{shooter} calls Network.setCacheDisabled without enabling the Network domain, so the " +
            $"command does nothing and the cache stays on.");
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
