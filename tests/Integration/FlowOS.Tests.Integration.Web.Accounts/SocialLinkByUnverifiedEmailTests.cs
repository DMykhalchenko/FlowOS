// SPDX-License-Identifier: Apache-2.0
using System.Net;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #5191 — the reproduction, INVERTED once the fix landed. Each assertion below was first written to
/// pass against the defect, and now states the refusal instead; the file is the same file on purpose.
/// </summary>
/// <remarks>
/// <para>The claim under test: <c>/account/google-callback</c> resolves an existing account by the email
/// the provider asserts, links the external login to it and signs in — and it never asks whether that
/// account ever PROVED the address. An account carries an address because somebody typed it.</para>
///
/// <para><b>The rule, and whose it is.</b> The link-by-email branch is deliberate and known —
/// <c>SocialSignupProvisioningTests</c>'s own doc names it. What was never ratified anywhere is that an
/// UNCONFIRMED address is enough to be let IN. Requiring proof changes who can sign in, so it went to the
/// owner: ruling 2026-09-06, option 2 of the three on the issue — link by an unconfirmed address is not
/// forbidden outright, being let in is. The door now refuses, sends a confirmation letter, and attaches
/// NO provider identity.</para>
///
/// <para><b>These assertions were INVERTED, not deleted.</b> A reproduction that gets deleted takes the
/// evidence with it and leaves the next reader a changelog entry saying something was fixed. The
/// unchanged control below is what keeps the inversion honest — it proves the fix refuses the unproven
/// case specifically, rather than refusing everything.</para>
/// </remarks>
public sealed class SocialLinkByUnverifiedEmailTests(SocialSignupWebFactory factory) : IClassFixture<SocialSignupWebFactory>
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


    // The defect, now the guard. Seeds an account whose email is UNCONFIRMED — which is what
    // CreatePlatformUser leaves it as, and what HandleChangeEmail deliberately resets it to — then walks
    // in through Google with that address and a provider key the account has never seen.
    [Fact]
    public async Task GoogleCallback_WithAnUnconfirmedAddress_IsRefused_AndAttachesNoLogin()
    {
        const string email = "typo-victim@flowos.local";

        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var victim = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380671110077"), email);
            var created = await userManager.CreateAsync(victim);
            Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));

            // The premise, asserted rather than assumed: nothing about this account proves the address.
            Assert.False(victim.EmailConfirmed);
        }

        using var client = NewClient();

        var callback = new HttpRequestMessage(HttpMethod.Get, "/account/google-callback?returnUrl=%2Ffeed");
        callback.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Google");
        callback.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, "google-key-stranger");
        callback.Headers.Add(FakeExternalAuthHandler.EmailHeader, email);
        callback.Headers.Add(FakeExternalAuthHandler.NameHeader, "Somebody Else Entirely");

        var response = await client.SendAsync(callback);

        // Back to the sign-in door with the refusal named — NOT to /feed, and not to the phone
        // interstitial a genuinely new account gets.
        var location = response.Headers.Location?.OriginalString ?? "";
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/account/sign-in", location, StringComparison.Ordinal);
        Assert.Contains("error=email_not_confirmed", location, StringComparison.Ordinal);
        Assert.DoesNotContain("/feed", location, StringComparison.Ordinal);

        // And — the half that matters more than the redirect — NO provider identity was attached. Refusing
        // the sign-in while linking anyway would leave the stranger a permanent way back in, granted by
        // the very request being refused. The account is also left unconfirmed: a refusal must not
        // confirm the address on the strength of the attempt it just rejected.
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var victim = await userManager.FindByEmailAsync(email);
            Assert.NotNull(victim);
            Assert.False(victim!.EmailConfirmed);

            var logins = await userManager.GetLoginsAsync(victim);
            Assert.Empty(logins);
        }
    }

    // THE CONTROL, and it is what makes the test above mean "confirmation is not consulted" rather than
    // "this door lets anyone in". A CONFIRMED address links and signs in too — so the door is not simply
    // broken, and the fix must keep this case working. Without this, requiring confirmation could be
    // "verified" by a change that refused everything.
    //
    // UNCHANGED by the fix. That is the point of it: it is what stops "requires confirmation" from being
    // satisfied by a door that refuses everyone.
    [Fact]
    public async Task GoogleCallback_WithAConfirmedAddress_LinksAndSignsIn()
    {
        const string email = "confirmed-owner@flowos.local";

        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var owner = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380671110088"), email);
            owner.EmailConfirmed = true;
            var created = await userManager.CreateAsync(owner);
            Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));
        }

        using var client = NewClient();

        var callback = new HttpRequestMessage(HttpMethod.Get, "/account/google-callback?returnUrl=%2Ffeed");
        callback.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Google");
        callback.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, "google-key-owner");
        callback.Headers.Add(FakeExternalAuthHandler.EmailHeader, email);
        callback.Headers.Add(FakeExternalAuthHandler.NameHeader, "The Actual Owner");

        var response = await client.SendAsync(callback);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/feed", response.Headers.Location?.OriginalString);
    }

    // The guard is not Google-only. #5168 means Facebook withholds the address today, so this branch is
    // unreachable in production RIGHT NOW — which is exactly why it needs a test: it becomes reachable the
    // day #5168 is fixed, and nothing about that fix would make anyone look here. The issue asked for all
    // the external-login branches, not the one that happens to fire.
    [Fact]
    public async Task FacebookCallback_WithAnUnconfirmedAddress_IsRefused_AndAttachesNoLogin()
    {
        const string email = "typo-victim-fb@flowos.local";

        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var victim = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380671110099"), email);
            var created = await userManager.CreateAsync(victim);
            Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));
            Assert.False(victim.EmailConfirmed);
        }

        using var client = NewClient();

        var callback = new HttpRequestMessage(HttpMethod.Get, "/account/facebook-callback?returnUrl=%2Ffeed");
        callback.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Facebook");
        callback.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, "facebook-key-stranger");
        callback.Headers.Add(FakeExternalAuthHandler.EmailHeader, email);
        callback.Headers.Add(FakeExternalAuthHandler.NameHeader, "Somebody Else Entirely");

        var response = await client.SendAsync(callback);

        var location = response.Headers.Location?.OriginalString ?? "";
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/account/sign-in", location, StringComparison.Ordinal);
        Assert.Contains("error=email_not_confirmed", location, StringComparison.Ordinal);

        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var victim = await userManager.FindByEmailAsync(email);
            Assert.NotNull(victim);
            Assert.Empty(await userManager.GetLoginsAsync(victim!));
        }
    }
}
