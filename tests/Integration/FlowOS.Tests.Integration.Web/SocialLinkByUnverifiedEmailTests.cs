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
/// #5191 — REPRODUCTION ONLY. These tests assert what the door does TODAY, so the defect stops being a
/// reading of three branches and becomes a run.
/// </summary>
/// <remarks>
/// <para>The claim under test: <c>/account/google-callback</c> resolves an existing account by the email
/// the provider asserts, links the external login to it and signs in — and it never asks whether that
/// account ever PROVED the address. An account carries an address because somebody typed it.</para>
///
/// <para><b>Why this file only reproduces and does not fix.</b> The link-by-email branch is deliberate
/// and known — <c>SocialSignupProvisioningTests</c>'s own doc names it («HandleGoogleCallback already has
/// its own "email matches an existing account" branch and would link+sign-in there»). What is NOT
/// ratified anywhere is that an UNCONFIRMED address is enough: no DEC, no page spec, no ADR mentions the
/// rule at all — it exists in code and in that test comment. Requiring confirmation changes who can sign
/// in, so it is the owner's call, not a quiet flip at the end of a session. The evidence lands first.</para>
///
/// <para><b>These assertions are written to be INVERTED, not deleted, when the fix lands</b> — each one
/// says which line becomes the expected behaviour. A reproduction test that gets deleted takes the
/// evidence with it, and the next reader has only a changelog entry saying something was fixed.</para>
/// </remarks>
public sealed class SocialLinkByUnverifiedEmailTests : IDisposable
{
    private readonly SocialSignupWebFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    // The whole defect in one run. Seeds an account whose email is UNCONFIRMED — which is what
    // CreatePlatformUser leaves it as, and what HandleChangeEmail deliberately resets it to — then walks
    // in through Google with that address and a provider key the account has never seen.
    //
    // WHEN #5191 IS FIXED this becomes: Assert.StartsWith("/account/sign-in", location) with an error
    // naming the refusal, and the account gains no login.
    [Fact]
    public async Task GoogleCallback_WithAnUnconfirmedAddress_LinksAndSignsIntoTheAccountAnyway()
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

        using var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var callback = new HttpRequestMessage(HttpMethod.Get, "/account/google-callback?returnUrl=%2Ffeed");
        callback.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Google");
        callback.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, "google-key-stranger");
        callback.Headers.Add(FakeExternalAuthHandler.EmailHeader, email);
        callback.Headers.Add(FakeExternalAuthHandler.NameHeader, "Somebody Else Entirely");

        var response = await client.SendAsync(callback);

        // TODAY: straight into the account. Not the phone interstitial a new account gets, not a refusal.
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/feed", response.Headers.Location?.OriginalString);

        // And the stranger's Google identity is now a permanent way back in.
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var victim = await userManager.FindByEmailAsync(email);
            Assert.NotNull(victim);

            var logins = await userManager.GetLoginsAsync(victim!);
            Assert.Contains(logins, l => l.LoginProvider == "Google" && l.ProviderKey == "google-key-stranger");
        }
    }

    // THE CONTROL, and it is what makes the test above mean "confirmation is not consulted" rather than
    // "this door lets anyone in". A CONFIRMED address links and signs in too — so the door is not simply
    // broken, and the fix must keep this case working. Without this, requiring confirmation could be
    // "verified" by a change that refused everything.
    //
    // WHEN #5191 IS FIXED this test is unchanged. That is the point of it.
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

        using var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var callback = new HttpRequestMessage(HttpMethod.Get, "/account/google-callback?returnUrl=%2Ffeed");
        callback.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Google");
        callback.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, "google-key-owner");
        callback.Headers.Add(FakeExternalAuthHandler.EmailHeader, email);
        callback.Headers.Add(FakeExternalAuthHandler.NameHeader, "The Actual Owner");

        var response = await client.SendAsync(callback);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/feed", response.Headers.Location?.OriginalString);
    }
}
