using System.Net;
using System.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Facebook;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #3349 — the doors into social auth, as opposed to the rooms behind them. SocialSignupProvisioningTests
/// covers the callbacks by injecting external login info directly (FakeExternalAuthHandler), which is why
/// two total, deterministic failures shipped and stayed green: the sign-in challenge produced properties
/// the callback could not read, and the link challenge sent the provider to a route that did not exist.
/// These tests exercise the real challenge endpoints and the real route table instead.
/// </summary>
public sealed class SocialAuthDoorTests(SocialAuthWebFactory factory) : IClassFixture<SocialAuthWebFactory>
{
    // One host for the class rather than one per [Fact] (#5256): these tests read the door's redirect, and none of them writes state a sibling could see.
    private readonly SocialAuthWebFactory _factory = factory;

    /// <summary>
    /// The challenge's AuthenticationProperties travel to the provider inside the <c>state</c> parameter and
    /// come back as what <c>GetExternalLoginInfoAsync()</c> reads. That call returns null — the single
    /// <c>*_failed</c> branch — unless Items carries "LoginProvider", which only
    /// ConfigureExternalAuthenticationProperties writes. So this asserts the exact key the callback needs,
    /// unprotected from the exact payload the provider will hand back.
    /// </summary>
    [Theory]
    [InlineData("Facebook", "/account/facebook-challenge", "www.facebook.com")]
    [InlineData("Google", "/account/google-challenge", "accounts.google.com")]
    public async Task SignInChallenge_TagsPropertiesWithTheLoginProvider(
        string provider, string challengePath, string expectedHost)
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await client.GetAsync($"{challengePath}?returnUrl=%2Fme%2Ffeed");

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        var location = response.Headers.Location;
        Assert.NotNull(location);
        Assert.Equal(expectedHost, location.Host);

        var state = HttpUtility.ParseQueryString(location.Query)["state"];
        Assert.False(string.IsNullOrEmpty(state), "the challenge carried no state");

        var properties = StateFormat(_factory, provider).Unprotect(state);
        Assert.NotNull(properties);
        Assert.True(
            properties.Items.TryGetValue("LoginProvider", out var loginProvider),
            "properties carry no LoginProvider — GetExternalLoginInfoAsync() will return null and the "
                + "callback will report a failure for every user");
        Assert.Equal(provider, loginProvider);
    }

    /// <summary>
    /// Both link handlers point the provider at these paths. Nothing mapped them, so the round trip ended on
    /// a 404 and no account was ever linked. Anonymous here, so the authorization redirect (302 to sign-in)
    /// is the pass condition — what matters is that the route exists at all.
    /// </summary>
    [Theory]
    [InlineData("/account/link-facebook-callback")]
    [InlineData("/account/link-google-callback")]
    public async Task LinkCallbackRoute_IsMapped(string path)
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await client.GetAsync(path);

        Assert.NotEqual(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        var location = response.Headers.Location;
        Assert.NotNull(location);
        var redirectPath = location.IsAbsoluteUri ? location.AbsolutePath : location.OriginalString;
        Assert.StartsWith("/account/sign-in", redirectPath, StringComparison.Ordinal);
    }

    /// <summary>
    /// The link challenge additionally stamps the user id as the xsrf token, so a returning external identity
    /// can only be attached to the account that started the link. Asserted on the sign-in door's absence of
    /// it too: an anonymous sign-in has no user to bind to.
    /// </summary>
    [Fact]
    public async Task SignInChallenge_CarriesNoXsrfUserId()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await client.GetAsync("/account/facebook-challenge?returnUrl=%2F");
        var state = HttpUtility.ParseQueryString(response.Headers.Location!.Query)["state"];
        var properties = StateFormat(_factory, "Facebook").Unprotect(state);

        Assert.NotNull(properties);
        Assert.False(properties.Items.ContainsKey("XsrfId"));
    }

    private static ISecureDataFormat<AuthenticationProperties> StateFormat(
        SocialAuthWebFactory factory, string provider)
        => provider == "Facebook"
            ? factory.Services.GetRequiredService<IOptionsMonitor<FacebookOptions>>()
                .Get(provider).StateDataFormat
            : factory.Services.GetRequiredService<IOptionsMonitor<GoogleOptions>>()
                .Get(provider).StateDataFormat;
}
