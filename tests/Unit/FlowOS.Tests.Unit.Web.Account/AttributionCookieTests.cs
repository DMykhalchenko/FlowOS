using FlowOS.Web.Account;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

public sealed class AttributionCookieTests
{
    [Fact]
    public void Resolve_ReturnsNull_WhenNoCookiePresent()
    {
        var context = new DefaultHttpContext();

        var attribution = AttributionCookie.Resolve(context);

        Assert.Null(attribution);
    }

    [Fact]
    public void Resolve_ReturnsNull_WhenCookieIsMalformedJson()
    {
        var context = HttpContextWithCookie("not-json");

        var attribution = AttributionCookie.Resolve(context);

        Assert.Null(attribution);
    }

    [Fact]
    public void Resolve_ReadsCapturedFields_FromTheUrlEncodedFirstTouchCookie()
    {
        // Mirrors exactly what wwwroot/js/attribution.js writes: encodeURIComponent(JSON.stringify({...})).
        var json = "{\"utmSource\":\"google\",\"utmMedium\":\"cpc\",\"utmCampaign\":\"spring-sale\"," +
                    "\"utmTerm\":null,\"utmContent\":null,\"referrerHost\":\"instagram.com\"}";
        var context = HttpContextWithCookie(Uri.EscapeDataString(json));

        var attribution = AttributionCookie.Resolve(context);

        Assert.NotNull(attribution);
        var value = attribution!.Value;
        Assert.Equal("google", value.UtmSource);
        Assert.Equal("cpc", value.UtmMedium);
        Assert.Equal("spring-sale", value.UtmCampaign);
        Assert.Equal("instagram.com", value.ReferrerHost);
    }

    [Fact]
    public void Resolve_ReturnsNull_WhenCapturedFieldsAreAllBlank()
    {
        var json = "{\"utmSource\":null,\"utmMedium\":null,\"utmCampaign\":null," +
                    "\"utmTerm\":null,\"utmContent\":null,\"referrerHost\":null}";
        var context = HttpContextWithCookie(Uri.EscapeDataString(json));

        var attribution = AttributionCookie.Resolve(context);

        Assert.Null(attribution);
    }

    private static HttpContext HttpContextWithCookie(string cookieValue)
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Cookie = $"{AttributionCookie.Name}={cookieValue}";
        return context;
    }

    // #7265 — the cookie is the only thing a scriptless door can read, so a first touch that outlived its
    // cookie must put the cookie back. A text guard, because there is no JavaScript test runner in this
    // repo: the behaviour is exercised by probe-7265-attribution-cookie-restored.js.
    [Fact]
    public void TheCaptureScript_RestoresTheCookie_WhenTheStoredFirstTouchHasNone()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
            dir = dir.Parent;
        var script = File.ReadAllText(Path.Combine(dir!.FullName, "src/Web/FlowOS.Web/wwwroot/js/attribution.js"));

        Assert.Contains("} else if (touched || !hasCookie()) {", script, StringComparison.Ordinal);
        Assert.Contains("writeCookie(stored);", script, StringComparison.Ordinal);
    }

    [Fact]
    public void ResolveLast_ReadsTheNestedLastTouch_AndResolveStaysTheFirst()
    {
        var json = "{\"utmMedium\":\"social\",\"last\":{\"utmMedium\":\"paid\",\"utmCampaign\":\"syntez-2026-12\"}}";
        var context = HttpContextWithCookie(Uri.EscapeDataString(json));

        Assert.Equal("social", AttributionCookie.Resolve(context)!.Value.UtmMedium);
        Assert.Equal("syntez-2026-12", AttributionCookie.ResolveLast(context)!.Value.UtmCampaign);
    }
}
