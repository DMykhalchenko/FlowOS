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
}
