// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Booking;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using Xunit;

namespace FlowOS.Tests.Component;

// #7269 — the line BookingPage logs when it shows the sign-in state must separate "no session cookie
// reached the server" from "a cookie came and was refused", and must carry no value from the request.
public sealed class SignInRequiredRequestShapeTests
{
    private static HttpRequest Request(string? cookie = null, string query = "", params (string Name, string Value)[] headers)
    {
        var context = new DefaultHttpContext();
        if (cookie is not null)
            context.Request.Headers.Cookie = cookie;
        context.Request.QueryString = new QueryString(query);
        foreach (var (name, value) in headers)
            context.Request.Headers[name] = new StringValues(value);
        return context.Request;
    }

    [Fact]
    public void NoCookies_ReportsNoIdentityCookie()
    {
        var shape = SignInRequiredRequestShape.From(Request());

        Assert.False(shape.IdentityCookiePresent);
        Assert.Equal("absent", shape.FetchSite);
        Assert.Equal("absent", shape.FetchDest);
    }

    [Fact]
    public void UnrelatedCookies_AreNotTheSession()
    {
        var shape = SignInRequiredRequestShape.From(Request(cookie: "theme=dark; .AspNetCore.Antiforgery.x=1"));

        Assert.False(shape.IdentityCookiePresent);
    }

    [Theory]
    [InlineData(".AspNetCore.Identity.Application=abc")]
    [InlineData(".AspNetCore.Identity.ApplicationC1=abc; .AspNetCore.Identity.ApplicationC2=def")]
    public void IdentityApplicationCookie_WholeOrChunked_IsPresent(string cookie)
    {
        var shape = SignInRequiredRequestShape.From(Request(cookie));

        Assert.True(shape.IdentityCookiePresent);
    }

    [Fact]
    public void FetchMetadataAndFosRef_AreReadWithoutTheirValuesLeakingIn()
    {
        var shape = SignInRequiredRequestShape.From(Request(
            query: "?fos_ref=secret-ref&utm_source=x",
            headers: [("Sec-Fetch-Site", "cross-site"), ("Sec-Fetch-Dest", "document")]));

        Assert.True(shape.HasFosRef);
        Assert.Equal("cross-site", shape.FetchSite);
        Assert.Equal("document", shape.FetchDest);
        Assert.DoesNotContain("secret-ref", shape.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void HeaderOutsideTheSpecVocabulary_CollapsesToOther()
    {
        var shape = SignInRequiredRequestShape.From(Request(
            headers: [("Sec-Fetch-Site", "alice@example.com"), ("Sec-Fetch-Dest", new string('x', 500))]));

        Assert.Equal("other", shape.FetchSite);
        Assert.Equal("other", shape.FetchDest);
    }
}
