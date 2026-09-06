using System.Net;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #4761 — a social sign-up used to trust any non-blank string as an email: the Facebook completion
/// form's typed value went straight to <c>CreateAsync</c> with <c>EmailConfirmed = true</c> and no shape
/// check, and the Google/Facebook OAuth claim paths trusted the provider's claim the same way. A
/// malformed value on any of the three doors must be rejected before an account is created under it,
/// never silently accepted as a new (and, for the person who already had an account, duplicate) identity.
/// </summary>
public sealed class SocialSignupEmailValidationTests(SocialSignupWebFactory factory) : IClassFixture<SocialSignupWebFactory>
{
    private readonly SocialSignupWebFactory _factory = Fresh(factory);

    // The OTP door partitions its rate limit per SOURCE, and the fake SMS sender is a host singleton —
    // both outlive a [Fact] now that the host is one per class (#5256). Its own source address and a
    // cleared sender per test restore exactly what a fresh host used to provide.
    private readonly string _sourceIp = $"198.51.100.{Interlocked.Increment(ref _sourceIpCounter) % 250 + 1}";

    private static int _sourceIpCounter;

    private HttpClient NewClient()
    {
        var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("CF-Connecting-IP", _sourceIp);
        return client;
    }

    private static SocialSignupWebFactory Fresh(SocialSignupWebFactory factory)
    {
        factory.FakeSender.Reset();
        return factory.ResetPlatformStore();
    }


    [Theory]
    [InlineData("not-an-email")]
    [InlineData("missing-domain@")]
    public async Task CompleteFacebookSignup_MalformedEmail_RedirectsWithInvalidEmailError_NoAccountCreated(
        string typedEmail)
    {
        using var client = NewClient();

        var request = new HttpRequestMessage(HttpMethod.Post, "/account/complete-facebook-signup")
        {
            Content = new FormUrlEncodedContent(
            [
                new KeyValuePair<string, string>("Email", typedEmail),
                new KeyValuePair<string, string>("ReturnUrl", "/feed"),
            ]),
        };
        request.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Facebook");
        request.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, "facebook-key-4761");
        request.Headers.Add(FakeExternalAuthHandler.NameHeader, "Typo Prone User");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location?.OriginalString;
        Assert.NotNull(location);
        Assert.StartsWith("/account/complete-facebook-signup-form", location);
        Assert.Contains("error=invalid_email", location);

        await AssertNoAccountWasCreatedAsync();
    }

    [Fact]
    public async Task GoogleCallback_MalformedEmailClaim_RedirectsToSignInError_NoAccountCreated()
    {
        using var client = NewClient();

        var request = new HttpRequestMessage(HttpMethod.Get, "/account/google-callback?returnUrl=%2Ffeed");
        request.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Google");
        request.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, "google-key-4761");
        request.Headers.Add(FakeExternalAuthHandler.EmailHeader, "not-an-email");
        request.Headers.Add(FakeExternalAuthHandler.NameHeader, "Malformed Claim User");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location?.OriginalString;
        Assert.NotNull(location);
        Assert.Contains("error=google_no_email", location);

        await AssertNoAccountWasCreatedAsync();
    }

    [Fact]
    public async Task FacebookCallback_MalformedEmailClaim_RoutesToCompletionForm_NoAccountCreated()
    {
        using var client = NewClient();

        var request = new HttpRequestMessage(HttpMethod.Get, "/account/facebook-callback?returnUrl=%2Ffeed");
        request.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Facebook");
        request.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, "facebook-key-4761b");
        request.Headers.Add(FakeExternalAuthHandler.EmailHeader, "not-an-email");
        request.Headers.Add(FakeExternalAuthHandler.NameHeader, "Malformed Claim User");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location?.OriginalString;
        Assert.NotNull(location);
        Assert.StartsWith("/account/complete-facebook-signup", location);

        await AssertNoAccountWasCreatedAsync();
    }

    private async Task AssertNoAccountWasCreatedAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        Assert.Empty(userManager.Users);
    }
}
