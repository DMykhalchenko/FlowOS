using FlowOS.Web.Middleware;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

public sealed class SecurityHeadersMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_SetsAllRequiredSecurityHeaders()
    {
        var context = new DefaultHttpContext();
        var middleware = new SecurityHeadersMiddleware(_ => Task.CompletedTask, MakeEnv("Production"), MakeConfig());

        await middleware.InvokeAsync(context);

        Assert.Equal("nosniff", context.Response.Headers["X-Content-Type-Options"].ToString());
        Assert.Equal("DENY", context.Response.Headers["X-Frame-Options"].ToString());
        Assert.Equal("no-referrer", context.Response.Headers["Referrer-Policy"].ToString());
        // #3537 — connect-src is back to bare 'self'. #3529 had added the photon origin because the
        // BROWSER made that call; the proxy means the browser calls only us, so the permission was
        // removed rather than left unused. Everything else stays as strict as it was.
        // #3838 — manifest-src 'self' added so the PWA manifest (served same-origin) can load; CSP's
        // manifest-src falls back to default-src ('none' here) when absent, which would otherwise block it.
        Assert.Equal(
            "default-src 'none'; base-uri 'self'; style-src 'self' 'unsafe-inline'; script-src 'self'; connect-src 'self'; img-src 'self' data:; media-src 'self'; font-src 'self'; manifest-src 'self'; frame-src https://www.youtube-nocookie.com https://player.vimeo.com; frame-ancestors 'none'",
            context.Response.Headers["Content-Security-Policy"].ToString());
        Assert.Equal("none", context.Response.Headers["X-Permitted-Cross-Domain-Policies"].ToString());
    }

    // #3838 — Fetch/CSP: manifest-src inherits default-src when absent, and default-src is 'none' here.
    // Without an explicit manifest-src the browser refuses to load manifest.webmanifest at all, silently
    // failing installability (caught in review on PR #3844 before it shipped). Covers both CSP branches:
    // the app-wide policy (manifest.webmanifest is served from the app shell) and the Mini App path, which
    // gets its own from-scratch policy rather than inheriting the app-wide one.
    [Theory]
    [InlineData("/")]
    [InlineData("/telegram-miniapp/index.html")]
    public async Task InvokeAsync_AllowsTheManifestToLoad(string path)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        var middleware = new SecurityHeadersMiddleware(_ => Task.CompletedTask, MakeEnv("Production"), MakeConfig());

        await middleware.InvokeAsync(context);

        var csp = context.Response.Headers["Content-Security-Policy"].ToString();
        Assert.Contains("manifest-src 'self'", csp);
    }

    [Fact]
    public async Task InvokeAsync_CallsNextMiddleware()
    {
        var nextCalled = false;
        var context = new DefaultHttpContext();
        var middleware = new SecurityHeadersMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        }, MakeEnv("Production"), MakeConfig());

        await middleware.InvokeAsync(context);

        Assert.True(nextCalled);
    }

    [Theory]
    [InlineData("Production", true)]
    [InlineData("Staging", true)]
    [InlineData("Development", false)]
    public async Task InvokeAsync_HstsHeader_OnlyForNonDevelopment(string environmentName, bool expectHsts)
    {
        var context = new DefaultHttpContext();
        var middleware = new SecurityHeadersMiddleware(_ => Task.CompletedTask, MakeEnv(environmentName), MakeConfig());

        await middleware.InvokeAsync(context);

        var hsts = context.Response.Headers["Strict-Transport-Security"].ToString();
        if (expectHsts)
            Assert.Equal("max-age=31536000; includeSubDomains", hsts);
        else
            Assert.Empty(hsts);
    }

    // #2971 — the Telegram Mini App runs inside Telegram's webview (an IFRAME on Telegram Web) and needs
    // the bridge script from telegram.org, so it cannot live under `frame-ancestors 'none'` + `script-src
    // 'self'`. The exception is scoped to one path prefix; these tests exist to keep it scoped.
    [Fact]
    public async Task InvokeAsync_MiniAppPath_AllowsTelegramToFrameAndToServeTheBridgeScript()
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/telegram-miniapp/index.html";
        var middleware = new SecurityHeadersMiddleware(_ => Task.CompletedTask, MakeEnv("Production"), MakeConfig());

        await middleware.InvokeAsync(context);

        var csp = context.Response.Headers["Content-Security-Policy"].ToString();
        Assert.Contains("script-src 'self' https://telegram.org", csp);
        Assert.Contains("frame-ancestors https://web.telegram.org https://telegram.org", csp);

        // X-Frame-Options cannot express an allowlist, so it must be ABSENT here — sending DENY
        // alongside the frame-ancestors exception would block the very embedding it permits.
        Assert.Empty(context.Response.Headers["X-Frame-Options"].ToString());

        // The widened policy is widened in exactly two places and nowhere else: no 'unsafe-inline'
        // sneaks into styles, and nothing else may be framed or fetched.
        Assert.Contains("style-src 'self';", csp);
        Assert.DoesNotContain("unsafe-inline", csp);
        Assert.Contains("default-src 'none'", csp);
    }

    // The dangerous failure is a prefix match instead of a segment match: `/telegram-miniapp-evil` is a
    // DIFFERENT route, and if it inherited the exception, any page under it could be framed by Telegram
    // and load third-party script. StartsWithSegments is what prevents that — asserted, not assumed.
    [Theory]
    [InlineData("/")]
    [InlineData("/admin/settings")]
    [InlineData("/telegram-miniapp-evil/index.html")]
    [InlineData("/nested/telegram-miniapp/index.html")]
    public async Task InvokeAsync_EveryOtherPath_KeepsTheLockedDownPolicy(string path)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        var middleware = new SecurityHeadersMiddleware(_ => Task.CompletedTask, MakeEnv("Production"), MakeConfig());

        await middleware.InvokeAsync(context);

        var csp = context.Response.Headers["Content-Security-Policy"].ToString();
        Assert.Equal("DENY", context.Response.Headers["X-Frame-Options"].ToString());
        Assert.Contains("frame-ancestors 'none'", csp);
        Assert.Contains("script-src 'self';", csp);
        Assert.DoesNotContain("telegram.org", csp);
    }

    // #2636 — with a GTM container configured, the analytics hosts join script-src + connect-src ONLY.
    [Fact]
    public async Task InvokeAsync_WhenGtmConfigured_WidensScriptAndConnect_ButNotImg()
    {
        var context = new DefaultHttpContext();
        var middleware = new SecurityHeadersMiddleware(
            _ => Task.CompletedTask,
            MakeEnv("Staging"),
            // Suggestions off, so this stays a test about GTM alone rather than about GTM plus
            // whatever the default provider happens to add to the same directive (#3529).
            MakeConfig("GTM-PD358J4X", suggestionProvider: "none"));

        await middleware.InvokeAsync(context);

        var csp = context.Response.Headers["Content-Security-Policy"].ToString();
        Assert.Contains("script-src 'self' https://www.googletagmanager.com;", csp);
        Assert.Contains("connect-src 'self' https://*.google-analytics.com https://*.googletagmanager.com https://*.analytics.google.com https://analytics.google.com https://www.google.com;", csp);
        // ADR-0011: media stays non-extractable — the image directive is never widened for analytics.
        Assert.Contains("img-src 'self' data:;", csp);
        Assert.DoesNotContain("googletagmanager.com https://*.google-analytics.com data", csp);
    }

    [Fact]
    public async Task InvokeAsync_WhenGtmNotConfigured_KeepsStrictSelf()
    {
        var context = new DefaultHttpContext();
        var middleware = new SecurityHeadersMiddleware(
            _ => Task.CompletedTask, MakeEnv("Production"), MakeConfig(suggestionProvider: "none"));

        await middleware.InvokeAsync(context);

        var csp = context.Response.Headers["Content-Security-Policy"].ToString();
        Assert.Contains("script-src 'self';", csp);
        Assert.Contains("connect-src 'self';", csp);
        Assert.DoesNotContain("googletagmanager", csp);
    }

    // #3518 gave the Maps key ONE directive — frame-src, for the studio-location embed iframe. #3519 adds
    // the second consumer of the same key: Places Autocomplete is the Maps JS API, so it needs script-src
    // (the loader and its runtime chunks) and connect-src (the Places endpoint) as well. The assertion
    // this test used to carry — that script-src/connect-src stay 'self' with Maps on — is retired with
    // the behaviour it described, not weakened around.
    // #3529 narrowed this: the Maps KEY alone no longer opens script-src. It opens frame-src (the embed
    // map, #3518), and the SCRIPT directive now follows the suggestion PROVIDER instead — a key set for
    // the map must not silently authorise a Google script the surface is not using.
    [Fact]
    public async Task InvokeAsync_WhenMapsKeySetButProviderIsPhoton_OpensFrameSrcOnly_NotScriptSrc()
    {
        var context = new DefaultHttpContext();
        var middleware = new SecurityHeadersMiddleware(
            _ => Task.CompletedTask, MakeEnv("Staging"), MakeConfig(mapsApiKey: "AIzaTestKey"));

        await middleware.InvokeAsync(context);

        var csp = context.Response.Headers["Content-Security-Policy"].ToString();
        Assert.Contains("frame-src https://www.youtube-nocookie.com https://player.vimeo.com https://www.google.com;", csp);
        Assert.DoesNotContain("maps.googleapis.com", csp);
        Assert.DoesNotContain("maps.gstatic.com", csp);
        Assert.Contains("script-src 'self';", csp);
        Assert.Contains("img-src 'self' data:;", csp);
    }

    // The Google path still exists — it is now one option, and it opens exactly what it needs.
    [Fact]
    public async Task InvokeAsync_WhenProviderIsGoogle_WidensScriptAndConnectSrc_AndNotPhoton()
    {
        var context = new DefaultHttpContext();
        var middleware = new SecurityHeadersMiddleware(
            _ => Task.CompletedTask,
            MakeEnv("Staging"),
            MakeConfig(mapsApiKey: "AIzaTestKey", suggestionProvider: "google"));

        await middleware.InvokeAsync(context);

        var csp = context.Response.Headers["Content-Security-Policy"].ToString();
        Assert.Contains("script-src 'self' https://maps.googleapis.com https://maps.gstatic.com;", csp);
        Assert.Contains("connect-src 'self' https://maps.googleapis.com;", csp);
        Assert.DoesNotContain("photon", csp);
        Assert.Contains("img-src 'self' data:;", csp);
    }

    // #3537's security claim in one assertion, and it is the INVERSE of the one #3529 made here: with
    // suggestions proxied, the default policy grants the browser no geocoder host at all. connect-src is
    // bare 'self'.
    [Fact]
    public async Task InvokeAsync_ByDefault_GrantsNoGeocoderHost_ConnectSrcIsSelfOnly()
    {
        var context = new DefaultHttpContext();
        var middleware = new SecurityHeadersMiddleware(
            _ => Task.CompletedTask, MakeEnv("Production"), MakeConfig());

        await middleware.InvokeAsync(context);

        var csp = context.Response.Headers["Content-Security-Policy"].ToString();
        Assert.Contains("connect-src 'self';", csp);
        Assert.DoesNotContain("photon", csp);
        Assert.DoesNotContain("komoot", csp);
        Assert.Contains("script-src 'self';", csp);
        Assert.Contains("frame-src https://www.youtube-nocookie.com https://player.vimeo.com;", csp);
        Assert.Contains("img-src 'self' data:;", csp);
    }

    // DoD 4 of #3537 asked for the entry to be REMOVED, not merely unused — and those two states look
    // identical while the default config happens not to set anything. So configure a geocoder explicitly,
    // the way an operator moving to a self-hosted Photon would, and assert the policy still does not name
    // it: the browser is not permitted to reach the geocoder even when we are configured to.
    [Fact]
    public async Task InvokeAsync_EvenWithAGeocoderConfigured_TheBrowserIsNotPermittedToReachIt()
    {
        var context = new DefaultHttpContext();
        var middleware = new SecurityHeadersMiddleware(
            _ => Task.CompletedTask,
            MakeEnv("Production"),
            MakeConfig(photonBaseUrl: "https://geo.flowos.org/photon/"));

        await middleware.InvokeAsync(context);

        var csp = context.Response.Headers["Content-Security-Policy"].ToString();
        Assert.Contains("connect-src 'self';", csp);
        Assert.DoesNotContain("geo.flowos.org", csp);
    }

    // The control for every widening above: an unrecognised provider opens NOTHING. A typo must not
    // fall back to a service nobody named.
    [Fact]
    public async Task InvokeAsync_WhenProviderIsUnrecognised_OpensNeitherProvidersHosts()
    {
        var context = new DefaultHttpContext();
        var middleware = new SecurityHeadersMiddleware(
            _ => Task.CompletedTask,
            MakeEnv("Production"),
            MakeConfig(mapsApiKey: "AIzaTestKey", suggestionProvider: "typo"));

        await middleware.InvokeAsync(context);

        var csp = context.Response.Headers["Content-Security-Policy"].ToString();
        Assert.Contains("script-src 'self';", csp);
        Assert.Contains("connect-src 'self';", csp);
        Assert.DoesNotContain("photon", csp);
        Assert.DoesNotContain("maps.googleapis.com", csp);
    }

    // #9987 (a DAST finding, #9892) — the browser features the app has no use for are denied. The Mini App is the one surface that is not ours to restrict.
    [Theory]
    [InlineData("/")]
    [InlineData("/s/syntez")]
    [InlineData("/embed/s/syntez")]
    public async Task InvokeAsync_DeniesTheBrowserFeaturesTheAppDoesNotUse(string path)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        var middleware = new SecurityHeadersMiddleware(_ => Task.CompletedTask, MakeEnv("Production"), MakeConfig());

        await middleware.InvokeAsync(context);

        Assert.Equal("camera=(), microphone=(), geolocation=(), payment=(), usb=()", context.Response.Headers["Permissions-Policy"].ToString());
    }

    [Fact]
    public async Task InvokeAsync_LeavesTheMiniAppWithoutAPermissionsPolicy()
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/telegram-miniapp/index.html";
        var middleware = new SecurityHeadersMiddleware(_ => Task.CompletedTask, MakeEnv("Production"), MakeConfig());

        await middleware.InvokeAsync(context);

        Assert.False(context.Response.Headers.ContainsKey("Permissions-Policy"));
    }

    private static IWebHostEnvironment MakeEnv(string environmentName)
    {
        return new FakeWebHostEnvironment { EnvironmentName = environmentName };
    }

    private static IConfiguration MakeConfig(
        string? gtmContainerId = null,
        string? mapsApiKey = null,
        string? suggestionProvider = null,
        string? photonBaseUrl = null)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Analytics:Gtm:ContainerId"] = gtmContainerId,
                ["GoogleMaps:BrowserApiKey"] = mapsApiKey,
                ["Geo:SuggestionProvider"] = suggestionProvider,
                ["Geo:Photon:BaseUrl"] = photonBaseUrl,
            })
            .Build();
    }

    private sealed class FakeWebHostEnvironment : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "FlowOS.Web";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = "";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }
}
