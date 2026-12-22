using System.Globalization;
using FlowOS.Web.Localization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Localization;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// net11 Л2 — the web half of ICultureSource: the language is what the request-localization chain resolved, and a choice is kept in the cookie
// that chain reads, as the language switcher's endpoint kept it before it went through the source.
public sealed class WebCultureSourceTests
{
    private sealed class Accessor(HttpContext? context) : IHttpContextAccessor
    {
        public HttpContext? HttpContext { get; set; } = context;
    }

    private static string SetCookieOf(HttpContext context) => context.Response.Headers.SetCookie.ToString();

    [Theory]
    [InlineData("uk")]
    [InlineData("en")]
    public void Language_IsTheTwoLetterLanguageOfTheCultureInForce(string culture)
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            Assert.Equal(culture, new WebCultureSource(new Accessor(null), TimeProvider.System).Language);
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    [Fact]
    public void Remember_WritesTheCultureCookieTheRequestLocalizationChainReads()
    {
        var context = new DefaultHttpContext();

        new WebCultureSource(new Accessor(context), TimeProvider.System).Remember("en");

        var cookie = SetCookieOf(context);
        Assert.Contains(CookieRequestCultureProvider.DefaultCookieName + "=", cookie);
        Assert.Contains(Uri.EscapeDataString(CookieRequestCultureProvider.MakeCookieValue(new RequestCulture("en"))), cookie);
        Assert.DoesNotContain("secure", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Remember_MarksTheCookieSecureOnHttps()
    {
        var context = new DefaultHttpContext();
        context.Request.Scheme = "https";

        new WebCultureSource(new Accessor(context), TimeProvider.System).Remember("uk");

        Assert.Contains("secure", SetCookieOf(context), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Remember_OutsideARequest_IsRefusedRatherThanLost()
        => Assert.Throws<InvalidOperationException>(() => new WebCultureSource(new Accessor(null), TimeProvider.System).Remember("en"));
}
