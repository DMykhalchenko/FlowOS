// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Security.Claims;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #12175 — Google's own word on the address decides whether a callback may act on it. A claim Google marks unverified, or
// does not send, is no address: nothing is linked and nothing is created.
public sealed class GoogleEmailVerifiedTests(SocialSignupWebFactory factory) : IClassFixture<SocialSignupWebFactory>
{
    private readonly SocialSignupWebFactory _factory = Fresh(factory);

    private readonly string _sourceIp = $"198.51.101.{Interlocked.Increment(ref _sourceIpCounter) % 250 + 1}";

    private static int _sourceIpCounter;

    private static SocialSignupWebFactory Fresh(SocialSignupWebFactory factory)
    {
        factory.FakeSender.Reset();
        return factory.ResetPlatformStore();
    }

    private HttpClient NewClient()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("CF-Connecting-IP", _sourceIp);
        return client;
    }

    private async Task<HttpResponseMessage> GoogleCallbackAsync(string email, string key, string? verified)
    {
        using var client = NewClient();
        var callback = new HttpRequestMessage(HttpMethod.Get, "/account/google-callback?returnUrl=%2Ffeed");
        callback.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Google");
        callback.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, key);
        callback.Headers.Add(FakeExternalAuthHandler.EmailHeader, email);
        if (verified is not null)
            callback.Headers.Add(FakeExternalAuthHandler.EmailVerifiedHeader, verified);
        return await client.SendAsync(callback);
    }

    [Theory]
    [InlineData("False")]
    [InlineData("none")]
    public async Task GoogleCallback_WithAnAddressGoogleDoesNotVouchFor_LinksNothing(string verified)
    {
        const string email = "confirmed-here@flowos.local";
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var owner = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380671110099"), email);
            owner.EmailConfirmed = true;
            Assert.True((await userManager.CreateAsync(owner)).Succeeded);
        }

        var response = await GoogleCallbackAsync(email, "google-key-unverified", verified);

        var location = response.Headers.Location?.OriginalString ?? "";
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/account/sign-in", location, StringComparison.Ordinal);
        Assert.Contains("error=google_no_email", location, StringComparison.Ordinal);

        using var check = _factory.Services.CreateScope();
        var users = check.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var existing = await users.FindByEmailAsync(email);
        Assert.Empty(await users.GetLoginsAsync(existing!));
    }

    [Fact]
    public async Task GoogleCallback_WithAnUnverifiedNewAddress_CreatesNoAccount()
    {
        const string email = "nobody-vouches@flowos.local";

        var response = await GoogleCallbackAsync(email, "google-key-new", "False");

        Assert.Contains("error=google_no_email", response.Headers.Location?.OriginalString ?? "", StringComparison.Ordinal);
        using var check = _factory.Services.CreateScope();
        Assert.Null(await check.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().FindByEmailAsync(email));
    }

    // THE CONTROL: the same callback with the address verified goes on to the new-account step, so the refusals above are
    // the verified flag's doing and not a door that refuses every new address.
    [Fact]
    public async Task GoogleCallback_WithAVerifiedNewAddress_GoesOn()
    {
        var response = await GoogleCallbackAsync("vouched-for@flowos.local", "google-key-ok", null);

        var location = response.Headers.Location?.OriginalString ?? "";
        Assert.DoesNotContain("google_no_email", location, StringComparison.Ordinal);
        Assert.StartsWith("/account/complete-phone-signup", location, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"email":"a@b.c","email_verified":true}""", true)]
    [InlineData("""{"email":"a@b.c","email_verified":false}""", false)]
    [InlineData("""{"email":"a@b.c"}""", false)]
    public void TheGoogleOptions_CarryTheVerifiedFlagIntoAClaim(string userinfo, bool expected)
    {
        var options = new GoogleOptions();
        ExternalLoginClaims.MapGoogleEmailVerified(options.ClaimActions);
        var identity = new ClaimsIdentity();
        using var json = JsonDocument.Parse(userinfo);
        foreach (var action in options.ClaimActions)
            action.Run(json.RootElement, identity, "Google");

        Assert.Equal(expected, ExternalLoginClaims.IsGoogleEmailVerified(new ClaimsPrincipal(identity)));
    }
}
