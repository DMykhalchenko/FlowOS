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
        Assert.Equal(
            "default-src 'none'; base-uri 'self'; style-src 'self' 'unsafe-inline'; script-src 'self'; connect-src 'self'; img-src 'self' data:; font-src 'self'; frame-src 'none'; frame-ancestors 'none'",
            context.Response.Headers["Content-Security-Policy"].ToString());
        Assert.Equal("none", context.Response.Headers["X-Permitted-Cross-Domain-Policies"].ToString());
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
            _ => Task.CompletedTask, MakeEnv("Staging"), MakeConfig("GTM-PD358J4X"));

        await middleware.InvokeAsync(context);

        var csp = context.Response.Headers["Content-Security-Policy"].ToString();
        Assert.Contains("script-src 'self' https://www.googletagmanager.com;", csp);
        Assert.Contains("connect-src 'self' https://*.google-analytics.com https://*.googletagmanager.com https://*.analytics.google.com;", csp);
        // ADR-0011: media stays non-extractable — the image directive is never widened for analytics.
        Assert.Contains("img-src 'self' data:;", csp);
        Assert.DoesNotContain("googletagmanager.com https://*.google-analytics.com data", csp);
    }

    [Fact]
    public async Task InvokeAsync_WhenGtmNotConfigured_KeepsStrictSelf()
    {
        var context = new DefaultHttpContext();
        var middleware = new SecurityHeadersMiddleware(
            _ => Task.CompletedTask, MakeEnv("Production"), MakeConfig());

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
    [Fact]
    public async Task InvokeAsync_WhenMapsConfigured_WidensFrameScriptAndConnectSrc()
    {
        var context = new DefaultHttpContext();
        var middleware = new SecurityHeadersMiddleware(
            _ => Task.CompletedTask, MakeEnv("Staging"), MakeConfig(mapsApiKey: "AIzaTestKey"));

        await middleware.InvokeAsync(context);

        var csp = context.Response.Headers["Content-Security-Policy"].ToString();
        Assert.Contains("frame-src https://www.google.com;", csp);
        Assert.Contains("script-src 'self' https://maps.googleapis.com https://maps.gstatic.com;", csp);
        Assert.Contains("connect-src 'self' https://maps.googleapis.com;", csp);
        // img-src stays closed (ADR-0011): the autocomplete renders our own menu, so no Google image
        // is ever fetched — the media non-extractability guarantee is untouched by this feature.
        Assert.Contains("img-src 'self' data:;", csp);
    }

    [Fact]
    public async Task InvokeAsync_WhenMapsNotConfigured_FrameSrcStaysNone()
    {
        var context = new DefaultHttpContext();
        var middleware = new SecurityHeadersMiddleware(
            _ => Task.CompletedTask, MakeEnv("Production"), MakeConfig());

        await middleware.InvokeAsync(context);

        var csp = context.Response.Headers["Content-Security-Policy"].ToString();
        Assert.Contains("frame-src 'none';", csp);
        Assert.DoesNotContain("google.com", csp);
        // The control for the widening above: with no key, NEITHER directive Maps touches is opened —
        // an unconfigured environment keeps exactly the strict policy it had before #3518/#3519.
        Assert.Contains("script-src 'self';", csp);
        Assert.Contains("connect-src 'self';", csp);
    }

    private static IWebHostEnvironment MakeEnv(string environmentName)
    {
        return new FakeWebHostEnvironment { EnvironmentName = environmentName };
    }

    private static IConfiguration MakeConfig(string? gtmContainerId = null, string? mapsApiKey = null)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Analytics:Gtm:ContainerId"] = gtmContainerId,
                ["GoogleMaps:BrowserApiKey"] = mapsApiKey,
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
