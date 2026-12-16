using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Seeding;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Web;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #3842 — what the social doors do on a deployment that has no social provider at all. Staging was one:
/// <c>Auth:Social:Google:ClientId</c> and <c>Auth:Social:Facebook:AppId</c> were unset, so
/// <c>AddSocialProviders</c> registered neither scheme, and every <c>Results.Challenge</c> threw
/// "No authentication handler is registered for the scheme 'Google'" → HTTP 500 with an empty body, which
/// the browser renders as a blank page indistinguishable from a dropped connection.
///
/// SocialAuthDoorTests already exercises the two sign-in challenge doors against the real route table, and
/// stayed green throughout, because its fixture supplies the very credentials whose absence was the bug.
/// The distinguishing measurement is booting the app WITHOUT them; everything else here is the same.
///
/// The sign-in page has hidden its provider buttons since #988, and it did not help: these URLs are
/// anonymous and live regardless of what any page renders. A hidden button is not a closed door.
/// </summary>
public sealed class UnconfiguredSocialAuthDoorTests
{
    [Theory]
    [InlineData("/account/google-challenge", "google_unavailable")]
    [InlineData("/account/facebook-challenge", "facebook_unavailable")]
    public async Task SignInChallenge_RedirectsWithUnavailable_InsteadOfThrowing(
        string challengePath, string expectedError)
    {
        await using var factory = new UnconfiguredSocialAuthWebFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await client.GetAsync($"{challengePath}?returnUrl=%2Fme%2Ffeed");

        Assert.NotEqual(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(HttpStatusCode.Found, response.StatusCode);

        var location = response.Headers.Location;
        Assert.NotNull(location);
        var target = location.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString;
        Assert.StartsWith("/account/sign-in", target, StringComparison.Ordinal);

        var queryStart = target.IndexOf('?');
        Assert.True(queryStart >= 0, $"the redirect carried no query string: {target}");
        Assert.Equal(expectedError, HttpUtility.ParseQueryString(target[queryStart..])["error"]);
    }

    /// <summary>
    /// The link doors are the ones the bug report actually clicked, and they require auth — so this must be
    /// an AUTHENTICATED request or it proves nothing: an anonymous POST is redirected to sign-in before the
    /// handler runs, and would pass identically with the guard deleted. SocialLinkWebFactory signs the
    /// request in via a header and supplies no Auth:Social credentials, which is the reported state exactly.
    /// </summary>
    [Theory]
    [InlineData("/account/link-google", "error=link_unavailable")]
    [InlineData("/account/link-facebook", "error=facebook_link_unavailable")]
    public async Task LinkDoor_RedirectsWithUnavailable_InsteadOfAnEmpty500(string path, string expectedQuery)
    {
        using var factory = new SocialLinkWebFactory();
        var userId = await SeedUserAsync(factory);

        using var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new FormUrlEncodedContent([]),
        };
        request.Headers.Add(SeededUserAuthHandler.UserIdHeader, userId.ToString());

        var response = await client.SendAsync(request);

        Assert.NotEqual(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        var target = response.Headers.Location?.OriginalString;
        Assert.NotNull(target);
        Assert.StartsWith("/account/settings/security", target, StringComparison.Ordinal);
        Assert.Contains(expectedQuery, target, StringComparison.Ordinal);
    }

    /// <summary>
    /// The link door's control, and it is not optional: without it a guard that refuses UNCONDITIONALLY —
    /// an inverted <c>!</c>, or a scheme literal that drifted to <c>"google"</c>, which
    /// <c>AuthenticationSchemeProvider</c> compares ordinally and would never match — passes both cases of
    /// the theory above and leaves the suite green while every correctly configured deployment tells its
    /// users the provider is unavailable. That is the exact inverse of #3842 and just as silent.
    /// </summary>
    [Fact]
    public async Task WithCredentials_TheLinkDoorStillReachesTheProvider()
    {
        using var factory = new ConfiguredSocialLinkWebFactory();
        var userId = await SeedUserAsync(factory);

        using var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var request = new HttpRequestMessage(HttpMethod.Post, "/account/link-google")
        {
            Content = new FormUrlEncodedContent([]),
        };
        request.Headers.Add(SeededUserAuthHandler.UserIdHeader, userId.ToString());

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("accounts.google.com", response.Headers.Location!.Host);
    }

    private static async Task<Guid> SeedUserAsync(SocialLinkWebFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var email = $"link-unavailable-{Guid.NewGuid():N}@flowos.local";

        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For(email), email);
        user.EmailConfirmed = true;
        var created = await userManager.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));

        return user.Id;
    }

    /// <summary>
    /// The control. Without it, every assertion above passes for the wrong reason — a factory that failed to
    /// boot, a route that 404s, or a guard that refuses every request would all look identical to a guard
    /// that works. With credentials present the same challenge must reach the provider, so the difference
    /// between the two outcomes is the configuration and nothing else.
    /// </summary>
    [Fact]
    public async Task WithCredentials_TheSameChallengeStillReachesTheProvider()
    {
        await using var factory = new SocialAuthWebFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await client.GetAsync("/account/google-challenge?returnUrl=%2Fme%2Ffeed");

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("accounts.google.com", response.Headers.Location!.Host);
    }
}

internal sealed class UnconfiguredSocialAuthWebFactory : SocialAuthWebFactory
{
    protected override bool RegisterSocialProviders => false;
}

/// <summary>
/// <see cref="SocialLinkWebFactory"/> plus Auth:Social credentials — the seeded-user auth of the one and the
/// registered schemes of the other, which is the only combination that can exercise an AUTHENTICATED link
/// door against a configured provider. These go through <c>UseSetting</c> for the reason
/// <see cref="SocialAuthWebFactory"/> documents: Program.cs reads Auth:Social while building the service
/// collection, before any deferred ConfigureAppConfiguration delegate runs.
/// </summary>
internal sealed class ConfiguredSocialLinkWebFactory : SocialLinkWebFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Auth:Social:Google:ClientId", "test-client-id");
        builder.UseSetting("Auth:Social:Google:ClientSecret", "test-client-secret");
        builder.UseSetting("Auth:Social:Facebook:AppId", "test-app-id");
        builder.UseSetting("Auth:Social:Facebook:AppSecret", "test-app-secret");
        base.ConfigureWebHost(builder);
    }
}
