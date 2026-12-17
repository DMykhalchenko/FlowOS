// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.PlatformServices;
using Microsoft.AspNetCore.Http;

namespace FlowOS.Tests.Component;

public sealed class HttpRequestContextTests
{
    [Fact]
    public void WithoutARequest_NothingIsReadAndNothingIsWritten()
    {
        var context = new HttpRequestContext();

        Assert.False(context.HasRequest);
        Assert.False(context.IsAuthenticated);
        Assert.Null(context.GetCookie("a"));
        Assert.Equal(CancellationToken.None, context.RequestAborted);
        Assert.False(context.TrySet("a", "1", new ClientCookieOptions("/")));
        Assert.False(context.TryRemove("a", "/"));
    }

    [Fact]
    public void WithARequest_ReadsCookieHeaderAndQuery_AndWritesACookie()
    {
        var http = new DefaultHttpContext();
        http.Request.Headers.Cookie = "flowos-theme=dark";
        http.Request.Headers["X-Probe"] = "yes";
        http.Request.QueryString = new QueryString("?theme=dark");
        var context = HttpRequestContext.For(http);

        Assert.True(context.HasRequest);
        Assert.Equal("dark", context.GetCookie("flowos-theme"));
        Assert.Equal("yes", context.GetHeader("X-Probe"));
        Assert.Equal("dark", context.GetQuery("theme"));
        Assert.True(context.TrySet("k", "v", new ClientCookieOptions("/account", TimeSpan.FromMinutes(5))));
        var setCookie = http.Response.Headers.SetCookie.ToString();
        Assert.Contains("k=v", setCookie);
        Assert.Contains("path=/account", setCookie);
        Assert.Contains("httponly", setCookie);
    }

    [Fact]
    public void ClientIp_PrefersTheProxyHeader_AndCookiePrefixFindsAChunkedCookie()
    {
        var http = new DefaultHttpContext();
        http.Request.Headers["CF-Connecting-IP"] = "203.0.113.9";
        http.Request.Headers.Cookie = ".AspNetCore.Identity.ApplicationC1=x";
        var context = HttpRequestContext.For(http);

        Assert.Equal("203.0.113.9", context.ClientIp);
        Assert.True(context.HasCookieWithPrefix(".AspNetCore.Identity.Application"));
        Assert.False(context.HasCookieWithPrefix("other"));
        Assert.Null(new HttpRequestContext().ClientIp);
        Assert.False(new HttpRequestContext().HasCookieWithPrefix("a"));
    }

    [Fact]
    public void ThemePreference_IsDarkOnlyForTheDarkCookie()
    {
        var dark = new DefaultHttpContext();
        dark.Request.Headers.Cookie = "flowos-theme=dark";
        var odd = new DefaultHttpContext();
        odd.Request.Headers.Cookie = "flowos-theme=blue";

        Assert.Equal("dark", new CookieThemePreference(HttpRequestContext.For(dark)).Current);
        Assert.Equal("light", new CookieThemePreference(HttpRequestContext.For(odd)).Current);
        Assert.Equal("light", new CookieThemePreference(new HttpRequestContext()).Current);
    }

    [Fact]
    public void ARequestWhoseResponseHasStarted_RefusesTheWrite()
    {
        var http = new DefaultHttpContext();
        http.Features.Set<Microsoft.AspNetCore.Http.Features.IHttpResponseFeature>(new StartedResponse());
        var context = HttpRequestContext.For(http);

        Assert.False(context.TrySet("k", "v", new ClientCookieOptions("/")));
    }

    private sealed class StartedResponse : Microsoft.AspNetCore.Http.Features.HttpResponseFeature
    {
        public override bool HasStarted => true;
    }
}
