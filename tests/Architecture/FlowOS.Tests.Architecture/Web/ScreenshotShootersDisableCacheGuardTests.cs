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
    // #800: the six shooters now share one raw-CDP transport module (_cdp.js) instead of each
    // re-typing the CDP connection dance, so the cache-disable call itself moved there
    // (neverCache/setup). A shooter satisfies this guard either by carrying the literal call
    // directly (the pre-#800 shape) or by importing _cdp.js and invoking `setup(` or
    // `neverCache(` — either path reaches Network.setCacheDisabled before the first navigation.
    [Theory]
    [InlineData("cdpshot.js")]
    [InlineData("cropshot.js")]
    [InlineData("shot-all.js")]
    [InlineData("claims.js")]
    [InlineData("crop-claims.js")]
    public void Shooter_DisablesTheBrowserCache(string shooter)
    {
        var path = Path.Combine(FindRepoRoot(), ".claude", "skills", "verify", "scripts", shooter);
        Assert.True(File.Exists(path), $"{shooter} is missing — the verify skill's shooters moved without this guard following.");

        var source = File.ReadAllText(path);
        var callsDirectly = source.Contains("Network.setCacheDisabled", StringComparison.Ordinal);
        var usesSharedTransport = source.Contains("require('./_cdp')", StringComparison.Ordinal)
            && (source.Contains("setup(", StringComparison.Ordinal) || source.Contains("neverCache(", StringComparison.Ordinal));
        // #10046: a shooter may sit one layer higher, on _harness.js, whose open() runs _cdp.js's setup()
        // (asserted by SharedHarnessModule_RunsTheTransportSetup below) before the first navigation.
        var usesHarness = source.Contains("require('./_harness')", StringComparison.Ordinal)
            && source.Contains(".open(", StringComparison.Ordinal);

        Assert.True(
            callsDirectly || usesSharedTransport || usesHarness,
            $"{shooter} no longer disables the browser cache (directly, or via _cdp.js's setup/neverCache), " +
            $"so it can photograph a STALE stylesheet after a rebuild — a screenshot that certifies the " +
            $"wrong bytes (#3013, hit live on #2944).");

        // setCacheDisabled is a Network-domain command and is silently ignored unless the domain is
        // enabled — which would leave the guard above passing while the cache stayed on. The shared
        // module enables it itself (enableDomains/setup); a shooter calling it directly must too.
        if (callsDirectly)
        {
            Assert.True(
                source.Contains("Network.enable", StringComparison.Ordinal),
                $"{shooter} calls Network.setCacheDisabled without enabling the Network domain, so the " +
                $"command does nothing and the cache stays on.");
        }
    }

    // The shared module is where the guarantee actually lives now — if IT stops disabling the
    // cache, every shooter that trusts it silently loses this protection at once.
    [Fact]
    public void SharedTransportModule_DisablesTheBrowserCache()
    {
        var path = Path.Combine(FindRepoRoot(), ".claude", "skills", "verify", "scripts", "_cdp.js");
        Assert.True(File.Exists(path), "_cdp.js is missing — the shared raw-CDP transport module (#800) moved or was deleted.");

        var source = File.ReadAllText(path);
        Assert.True(
            source.Contains("Network.setCacheDisabled", StringComparison.Ordinal),
            "_cdp.js no longer disables the browser cache — every shooter that imports it for setup/neverCache " +
            "loses this protection at once (#3013, hit live on #2944).");
        Assert.True(
            source.Contains("Network.enable", StringComparison.Ordinal),
            "_cdp.js calls Network.setCacheDisabled without enabling the Network domain, so the command does nothing.");
    }

    // #10046: _harness.js is the layer probes and cdpshot.js now import. The cache is disabled in _cdp.js's
    // setup(); a harness that stopped calling it would take that guarantee from every shooter above it.
    [Fact]
    public void SharedHarnessModule_RunsTheTransportSetup()
    {
        var path = Path.Combine(FindRepoRoot(), ".claude", "skills", "verify", "scripts", "_harness.js");
        Assert.True(File.Exists(path), "_harness.js is missing — the verify skill's shared harness (#10046) moved without this guard following.");

        var source = File.ReadAllText(path);
        Assert.True(
            source.Contains("C.setup(", StringComparison.Ordinal),
            "_harness.js no longer calls the transport's setup(), so open() leaves the browser cache on — every shooter " +
            "built on it can photograph a STALE stylesheet (#3013).");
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
