// SPDX-License-Identifier: Apache-2.0
using System;
using System.Net;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #3228 — wiring regression for #3225: a NEW account created through the social-signup doors must be
/// provisioned as a Student (Student role + StudentProfile row) and must NOT get a studio tenant.
/// Before #3225 these doors called ProvisionStudioForUserAsync, so the account had a Host tenant but no
/// StudentProfile, and the student disciplines onboarding gate then threw student.profile_not_found.
/// The provisioning handler itself is covered by ActivateStudentFacetHandlerTests; this pins the
/// CALLBACK wiring, which requires a completed external login — supplied here by
/// <see cref="FakeExternalAuthHandler"/>.
///
/// #4821 changed the shape of all three doors below: none of them creates the account directly any
/// more. Each redirects to the phone interstitial (GET /account/complete-phone-signup), which used to
/// create the account itself once a phone number was posted.
///
/// #5143/DEC-117 changed it again: the phone step (POST /account/complete-phone-signup) now only
/// validates the number and sends an SMS code, redirecting to a THIRD step
/// (POST /account/complete-phone-signup/confirm) that verifies the code and only then creates the
/// account — with <c>PhoneNumberConfirmed = true</c> from the start, never from the typed value alone.
/// Every test here is therefore three requests on the SAME client, all carrying the same
/// <see cref="FakeExternalAuthHandler"/> headers (the external cookie is header-driven in this harness,
/// not persisted between requests) and reading the issued code back off
/// <see cref="SocialSignupWebFactory.FakeSender"/>, the same fake
/// <see cref="PhoneVerificationConfirmFlowTests"/> already uses for the same reason.
///
/// Scope: HandleGoogleCallback (GET /account/google-callback), HandleFacebookCallback's with-email
/// new-account branch (GET /account/facebook-callback), and HandleCompleteFacebookSignup
/// (POST /account/complete-facebook-signup) chained into HandleCompletePhoneSignup — all three
/// social-signup doors route new accounts through ProvisionStudentForNewUserAsync exactly once, at the
/// confirm step. The Facebook with-email branch was the third door #3225 missed; #3263 closed it.
/// </summary>
public sealed class SocialSignupProvisioningTests(SocialSignupWebFactory factory) : IClassFixture<SocialSignupWebFactory>
{
    private const string ValidPhone = "+380501234567";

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


    [Fact]
    public async Task GoogleCallback_NewAccount_RoutesToPhoneStep_ThenProvisionsStudent_NotStudio()
    {
        const string email = "new-google-user@flowos.local";

        using var client = NewClient();

        var callback = new HttpRequestMessage(HttpMethod.Get, "/account/google-callback?returnUrl=%2Ffeed");
        callback.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Google");
        callback.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, "google-key-3228");
        callback.Headers.Add(FakeExternalAuthHandler.EmailHeader, email);
        callback.Headers.Add(FakeExternalAuthHandler.NameHeader, "New Google User");

        var callbackResponse = await client.SendAsync(callback);

        // #4821 — no account yet: routed to the phone interstitial, not into the app.
        Assert.Equal(HttpStatusCode.Redirect, callbackResponse.StatusCode);
        var callbackLocation = callbackResponse.Headers.Location?.OriginalString;
        Assert.NotNull(callbackLocation);
        Assert.StartsWith("/account/complete-phone-signup?", callbackLocation);
        Assert.DoesNotContain("email=", callbackLocation); // Google's claim already carries it.

        await CompletePhoneStepsAsync(client, "Google", "google-key-3228", email, "New Google User", formEmail: string.Empty);

        await AssertProvisionedAsStudentAsync(email, ValidPhone);
    }

    [Fact]
    public async Task FacebookCallback_NewAccountWithEmail_RoutesToPhoneStep_ThenProvisionsStudent_NotStudio()
    {
        const string email = "new-facebook-email-user@flowos.local";

        using var client = NewClient();

        // The common case: Facebook shares an email, so the callback reaches the with-email
        // new-account branch directly. #3263: this branch used to call ProvisionStudioForUserAsync,
        // silently making the newcomer a studio host; #4821 changed it from creating the account
        // outright to routing through the phone interstitial first.
        var callback = new HttpRequestMessage(HttpMethod.Get, "/account/facebook-callback?returnUrl=%2Ffeed");
        callback.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Facebook");
        callback.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, "facebook-key-3263");
        callback.Headers.Add(FakeExternalAuthHandler.EmailHeader, email);
        callback.Headers.Add(FakeExternalAuthHandler.NameHeader, "New Facebook Email User");

        var callbackResponse = await client.SendAsync(callback);

        Assert.Equal(HttpStatusCode.Redirect, callbackResponse.StatusCode);
        var callbackLocation = callbackResponse.Headers.Location?.OriginalString;
        Assert.NotNull(callbackLocation);
        Assert.StartsWith("/account/complete-phone-signup?", callbackLocation);

        await CompletePhoneStepsAsync(client, "Facebook", "facebook-key-3263", email, "New Facebook Email User", formEmail: string.Empty);

        await AssertProvisionedAsStudentAsync(email, ValidPhone);
    }

    [Fact]
    public async Task CompleteFacebookSignup_NewAccount_ChainsToPhoneStep_ThenProvisionsStudent_NotStudio()
    {
        const string email = "new-facebook-user@flowos.local";

        using var client = NewClient();

        // Facebook withheld the email at the provider, so it arrives via the completion form rather
        // than an external claim; the external login carries only the provider key + name.
        var emailStep = new HttpRequestMessage(HttpMethod.Post, "/account/complete-facebook-signup")
        {
            Content = new FormUrlEncodedContent(
            [
                new KeyValuePair<string, string>("Email", email),
                new KeyValuePair<string, string>("ReturnUrl", "/feed"),
            ]),
        };
        emailStep.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Facebook");
        emailStep.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, "facebook-key-3228");
        emailStep.Headers.Add(FakeExternalAuthHandler.NameHeader, "New Facebook User");

        var emailStepResponse = await client.SendAsync(emailStep);

        // #4821 — chained into the phone interstitial, carrying the just-typed email as a hidden field
        // (it never went through a provider claim HandleCompletePhoneSignup could re-read).
        Assert.Equal(HttpStatusCode.Redirect, emailStepResponse.StatusCode);
        var emailStepLocation = emailStepResponse.Headers.Location?.OriginalString;
        Assert.NotNull(emailStepLocation);
        Assert.StartsWith("/account/complete-phone-signup?", emailStepLocation);
        Assert.Contains($"email={Uri.EscapeDataString(email)}", emailStepLocation);

        await CompletePhoneStepsAsync(client, "Facebook", "facebook-key-3228", email, "New Facebook User", formEmail: email);

        await AssertProvisionedAsStudentAsync(email, ValidPhone);
    }

    /// <summary>
    /// #5143/DEC-117's own claim, at the HTTP door rather than the handler unit: a wrong code must not
    /// create the account. <see cref="PhoneVerificationConfirmFlowTests"/> already proves the OTP
    /// aggregate rejects a wrong guess; this proves the DOOR never reaches <c>CreateAsync</c> when it
    /// does — the gap #5143 exists to close was never "does Verify reject a bad code", it was "does
    /// anything upstream of account creation actually call Verify at all".
    /// </summary>
    [Fact]
    public async Task GoogleCallback_WrongCode_DoesNotCreateAccount()
    {
        const string email = "wrong-code-google-user@flowos.local";

        using var client = NewClient();

        var callback = new HttpRequestMessage(HttpMethod.Get, "/account/google-callback?returnUrl=%2Ffeed");
        callback.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Google");
        callback.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, "google-key-wrong-code");
        callback.Headers.Add(FakeExternalAuthHandler.EmailHeader, email);
        callback.Headers.Add(FakeExternalAuthHandler.NameHeader, "Wrong Code User");
        await client.SendAsync(callback);

        var phoneRequest = new HttpRequestMessage(HttpMethod.Post, "/account/complete-phone-signup")
        {
            Content = new FormUrlEncodedContent(
            [
                new KeyValuePair<string, string>("PhoneNumber", ValidPhone),
                new KeyValuePair<string, string>("Email", string.Empty),
                new KeyValuePair<string, string>("ReturnUrl", "/feed"),
            ]),
        };
        phoneRequest.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Google");
        phoneRequest.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, "google-key-wrong-code");
        phoneRequest.Headers.Add(FakeExternalAuthHandler.EmailHeader, email);
        phoneRequest.Headers.Add(FakeExternalAuthHandler.NameHeader, "Wrong Code User");
        await client.SendAsync(phoneRequest);

        // Derived from the code actually issued, never a hardcoded literal (caught in review, #5143):
        // GenerateCode() is a uniform 6-digit draw, so a fixed guess ("000000") has a real, if tiny,
        // chance of matching it — a flake this codebase's own evidence standard treats as a defect to
        // close, not a probability to accept. Incrementing one digit (mod 10) guarantees a mismatch.
        var issuedText = _factory.FakeSender.LastSentText;
        Assert.NotNull(issuedText);
        var issuedCode = System.Text.RegularExpressions.Regex.Match(issuedText!, @"\d{6}").Value;
        Assert.NotEmpty(issuedCode);
        var wrongCode = ((char)('0' + (issuedCode[0] - '0' + 1) % 10)) + issuedCode[1..];

        var confirmRequest = new HttpRequestMessage(HttpMethod.Post, "/account/complete-phone-signup/confirm")
        {
            Content = new FormUrlEncodedContent(
            [
                new KeyValuePair<string, string>("PhoneNumber", ValidPhone),
                new KeyValuePair<string, string>("Code", wrongCode),
                new KeyValuePair<string, string>("Email", string.Empty),
                new KeyValuePair<string, string>("ReturnUrl", "/feed"),
                // #5205 — a real form always posts this, and the name is checked BEFORE the OTP is
                // spent, so omitting it here would make this test measure the name refusal instead of
                // the wrong-code refusal it exists for. Its subject is unchanged; only the form is
                // complete now.
                new KeyValuePair<string, string>("FullName", "Wrong Code User"),
            ]),
        };
        confirmRequest.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Google");
        confirmRequest.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, "google-key-wrong-code");
        confirmRequest.Headers.Add(FakeExternalAuthHandler.EmailHeader, email);
        confirmRequest.Headers.Add(FakeExternalAuthHandler.NameHeader, "Wrong Code User");

        var confirmResponse = await client.SendAsync(confirmRequest);

        Assert.Equal(HttpStatusCode.Redirect, confirmResponse.StatusCode);
        var location = confirmResponse.Headers.Location?.OriginalString;
        Assert.NotNull(location);
        Assert.StartsWith("/account/complete-phone-signup-form?phase=code", location);
        Assert.Contains("error=otp_incorrect", location);

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        Assert.Null(await userManager.FindByEmailAsync(email));
    }

    /// <summary>
    /// #5143 — the double-submit guard <see cref="HandleCompletePhoneSignup"/> already had (two tabs,
    /// same email) must still short-circuit BEFORE an SMS is sent: there is no new account to verify a
    /// phone for, so sending one would just be a wasted send with nothing on the other end reading it.
    ///
    /// Reaches the phone step directly, WITHOUT visiting <c>/account/google-callback</c> first:
    /// <c>HandleGoogleCallback</c> already has its own "email matches an existing account" branch and
    /// would link+sign-in there, never reaching this door at all — this test is for the race the phone
    /// step's OWN guard exists for (two tabs, the account created by the other tab between this tab's
    /// callback and its phone-step submit), which <see cref="FakeExternalAuthHandler"/>'s per-request,
    /// header-driven external login lets this test reach directly.
    /// </summary>
    [Fact]
    public async Task ExistingAccountEmail_SkipsOtpEntirely_LinksAndSignsIn()
    {
        const string email = "existing-account-user@flowos.local";

        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var existing = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380671110099"), email);
            // #5191 — CONFIRMED, and now deliberately so rather than by default. This test is about the
            // double-submit race, not about proof of address; since #5191 an unconfirmed address is
            // refused at this same door, so leaving the fixture on CreatePlatformUser's default would
            // have made it assert the refusal instead of the race it is named for. The unconfirmed
            // variant has its own test below.
            existing.EmailConfirmed = true;
            var created = await userManager.CreateAsync(existing);
            Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));
        }

        using var client = NewClient();

        var phoneRequest = new HttpRequestMessage(HttpMethod.Post, "/account/complete-phone-signup")
        {
            Content = new FormUrlEncodedContent(
            [
                new KeyValuePair<string, string>("PhoneNumber", ValidPhone),
                new KeyValuePair<string, string>("Email", string.Empty),
                new KeyValuePair<string, string>("ReturnUrl", "/feed"),
            ]),
        };
        phoneRequest.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Google");
        phoneRequest.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, "google-key-existing");
        phoneRequest.Headers.Add(FakeExternalAuthHandler.EmailHeader, email);
        phoneRequest.Headers.Add(FakeExternalAuthHandler.NameHeader, "Existing Account User");

        var phoneResponse = await client.SendAsync(phoneRequest);

        // Straight to ReturnUrl — never to the code step, and no SMS sent for it.
        Assert.Equal(HttpStatusCode.Redirect, phoneResponse.StatusCode);
        Assert.Equal("/feed", phoneResponse.Headers.Location?.OriginalString);
        Assert.Null(_factory.FakeSender.LastSentText);
    }

    /// <summary>
    /// #5191, caught in review by QA — <c>HandleCompleteFacebookSignup</c>'s own existing-account branch,
    /// which I had guarded but not tested, and which is reachable TODAY.
    /// </summary>
    /// <remarks>
    /// I had written that "the Facebook branches are unreachable today (#5168)". That is true of
    /// <c>facebook-callback</c>'s branch and FALSE of this one, and the two were conflated under one
    /// sentence. The email here is TYPED BY THE PERSON on the manual-email interstitial, not read from a
    /// provider claim — so it does not inherit the callback's unreachability. It is stronger than that:
    /// because #5168 means Facebook never returns an address, the interstitial is the ONLY Facebook path
    /// that fires today, which makes this the branch most in need of the test it did not have.
    /// </remarks>
    [Fact]
    public async Task CompleteFacebookSignup_WithATypedUnconfirmedAddress_IsRefused_AndAttachesNoLogin()
    {
        const string email = "typed-unconfirmed@flowos.local";

        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var victim = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380671110055"), email);
            var created = await userManager.CreateAsync(victim);
            Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));
            Assert.False(victim.EmailConfirmed);
        }

        using var client = NewClient();

        var request = new HttpRequestMessage(HttpMethod.Post, "/account/complete-facebook-signup")
        {
            Content = new FormUrlEncodedContent(
            [
                new KeyValuePair<string, string>("Email", email),
                new KeyValuePair<string, string>("ReturnUrl", "/feed"),
            ]),
        };
        request.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Facebook");
        request.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, "facebook-key-typed-stranger");
        request.Headers.Add(FakeExternalAuthHandler.NameHeader, "Somebody Else Entirely");

        var response = await client.SendAsync(request);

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

    /// <summary>
    /// #5191, also caught in review by QA — phase TWO of the phone signup. My commit message claimed both
    /// phases were tested; only phase one was.
    /// </summary>
    /// <remarks>
    /// This branch exists for the race where the account appears BETWEEN phase one and phase two, so the
    /// test has to reproduce that ordering rather than seed up front: seed nothing, run phase one (which
    /// sends the code because no account exists yet), create the unconfirmed account, then submit the
    /// real code. Seeding first would make phase one refuse and phase two never run — the test would pass
    /// while proving nothing about the line it is named for.
    /// </remarks>
    [Fact]
    public async Task CompletePhoneSignupConfirm_WhenTheAccountAppearsMidFlow_Unconfirmed_IsRefused()
    {
        const string email = "mid-flow-unconfirmed@flowos.local";

        using var client = NewClient();

        var phoneRequest = new HttpRequestMessage(HttpMethod.Post, "/account/complete-phone-signup")
        {
            Content = new FormUrlEncodedContent(
            [
                new KeyValuePair<string, string>("PhoneNumber", ValidPhone),
                new KeyValuePair<string, string>("Email", string.Empty),
                new KeyValuePair<string, string>("ReturnUrl", "/feed"),
            ]),
        };
        phoneRequest.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Google");
        phoneRequest.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, "google-key-mid-flow");
        phoneRequest.Headers.Add(FakeExternalAuthHandler.EmailHeader, email);
        phoneRequest.Headers.Add(FakeExternalAuthHandler.NameHeader, "Mid Flow User");
        await client.SendAsync(phoneRequest);

        var issuedText = _factory.FakeSender.LastSentText;
        Assert.NotNull(issuedText);
        var issuedCode = System.Text.RegularExpressions.Regex.Match(issuedText!, @"\d{6}").Value;
        Assert.NotEmpty(issuedCode);

        // The race: the other tab finishes now, leaving an account whose address is unproven.
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var appeared = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380671110066"), email);
            var created = await userManager.CreateAsync(appeared);
            Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));
            Assert.False(appeared.EmailConfirmed);
        }

        var confirmRequest = new HttpRequestMessage(HttpMethod.Post, "/account/complete-phone-signup/confirm")
        {
            Content = new FormUrlEncodedContent(
            [
                new KeyValuePair<string, string>("PhoneNumber", ValidPhone),
                new KeyValuePair<string, string>("Code", issuedCode),
                new KeyValuePair<string, string>("Email", string.Empty),
                new KeyValuePair<string, string>("ReturnUrl", "/feed"),
            ]),
        };
        confirmRequest.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Google");
        confirmRequest.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, "google-key-mid-flow");
        confirmRequest.Headers.Add(FakeExternalAuthHandler.EmailHeader, email);
        confirmRequest.Headers.Add(FakeExternalAuthHandler.NameHeader, "Mid Flow User");

        var confirmResponse = await client.SendAsync(confirmRequest);

        var location = confirmResponse.Headers.Location?.OriginalString ?? "";
        Assert.Equal(HttpStatusCode.Redirect, confirmResponse.StatusCode);
        Assert.StartsWith("/account/sign-in", location, StringComparison.Ordinal);
        Assert.Contains("error=email_not_confirmed", location, StringComparison.Ordinal);

        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var appeared = await userManager.FindByEmailAsync(email);
            Assert.NotNull(appeared);
            Assert.Empty(await userManager.GetLoginsAsync(appeared!));
        }
    }

    /// <summary>
    /// #5191 — the SAME double-submit door, with the one thing changed that the rule is about: the
    /// existing account never proved its address. The race short-circuit must not become a second way in.
    /// </summary>
    /// <remarks>
    /// This door is not reachable from <c>SocialLinkByUnverifiedEmailTests</c>, which walks the provider
    /// callbacks — the callback branch refuses first and never gets here. So without this test the guard
    /// on <c>HandleCompletePhoneSignup</c> would be code nothing runs, and the whole point of #5191 was
    /// that the rule holds on every path that finds an account by email, not just the one that fires.
    /// </remarks>
    [Fact]
    public async Task ExistingAccountEmail_ThatIsUnconfirmed_IsRefused_AndAttachesNoLogin()
    {
        const string email = "unconfirmed-race-user@flowos.local";

        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var existing = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380671110044"), email);
            var created = await userManager.CreateAsync(existing);
            Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));
            Assert.False(existing.EmailConfirmed);
        }

        using var client = NewClient();

        var phoneRequest = new HttpRequestMessage(HttpMethod.Post, "/account/complete-phone-signup")
        {
            Content = new FormUrlEncodedContent(
            [
                new KeyValuePair<string, string>("PhoneNumber", ValidPhone),
                new KeyValuePair<string, string>("Email", string.Empty),
                new KeyValuePair<string, string>("ReturnUrl", "/feed"),
            ]),
        };
        phoneRequest.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Google");
        phoneRequest.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, "google-key-unconfirmed-race");
        phoneRequest.Headers.Add(FakeExternalAuthHandler.EmailHeader, email);
        phoneRequest.Headers.Add(FakeExternalAuthHandler.NameHeader, "Somebody Else Entirely");

        var phoneResponse = await client.SendAsync(phoneRequest);

        var location = phoneResponse.Headers.Location?.OriginalString ?? "";
        Assert.Equal(HttpStatusCode.Redirect, phoneResponse.StatusCode);
        Assert.StartsWith("/account/sign-in", location, StringComparison.Ordinal);
        Assert.Contains("error=email_not_confirmed", location, StringComparison.Ordinal);

        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var existing = await userManager.FindByEmailAsync(email);
            Assert.NotNull(existing);
            Assert.Empty(await userManager.GetLoginsAsync(existing!));
        }
    }

    /// <summary>
    /// #5143 — caught in review: the typed number can already be a DIFFERENT account's key (UserName is
    /// the canonical phone, unique) even when the two accounts' emails don't match at all. Verifying the
    /// code anyway would silently flip PhoneNumberConfirmed on that unrelated account (a side effect of
    /// VerifyPhoneVerificationCodeCommand's own ConfirmAsync call, keyed on the phone alone) before
    /// CreateAsync fails on the same UserName-uniqueness violation — so the refusal must land before any
    /// SMS is sent (phase 1) or, defensively, before verification is even attempted (phase 2/confirm, not
    /// exercised separately here since phase 1 already refuses).
    /// </summary>
    [Fact]
    public async Task PhoneAlreadyBelongsToADifferentAccount_RefusesBeforeSendingOtp_NeverTouchesThatAccount()
    {
        const string existingEmail = "phone-owner@flowos.local";
        const string newEmail = "different-person-same-phone@flowos.local";

        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var existing = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create(ValidPhone), existingEmail);
            existing.PhoneNumberConfirmed = false; // deliberately unconfirmed — the case this guard protects
            var created = await userManager.CreateAsync(existing);
            Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));
        }

        using var client = NewClient();

        var phoneRequest = new HttpRequestMessage(HttpMethod.Post, "/account/complete-phone-signup")
        {
            Content = new FormUrlEncodedContent(
            [
                new KeyValuePair<string, string>("PhoneNumber", ValidPhone),
                new KeyValuePair<string, string>("Email", string.Empty),
                new KeyValuePair<string, string>("ReturnUrl", "/feed"),
            ]),
        };
        phoneRequest.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Google");
        phoneRequest.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, "google-key-collision");
        phoneRequest.Headers.Add(FakeExternalAuthHandler.EmailHeader, newEmail);
        phoneRequest.Headers.Add(FakeExternalAuthHandler.NameHeader, "Different Person");

        var phoneResponse = await client.SendAsync(phoneRequest);

        Assert.Equal(HttpStatusCode.Redirect, phoneResponse.StatusCode);
        var location = phoneResponse.Headers.Location?.OriginalString;
        Assert.NotNull(location);
        Assert.StartsWith("/account/sign-in?", location);
        Assert.Contains("error=phone_already_registered", location);

        // No SMS sent, no account created for the new email, and the existing account's own
        // (deliberately unconfirmed) phone is untouched — this refusal never reached ConfirmAsync.
        Assert.Null(_factory.FakeSender.LastSentText);
        using var scope2 = _factory.Services.CreateScope();
        var users = scope2.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        Assert.Null(await users.FindByEmailAsync(newEmail));
        var untouched = await users.FindByEmailAsync(existingEmail);
        Assert.NotNull(untouched);
        Assert.False(untouched!.PhoneNumberConfirmed);
    }

    /// <summary>
    /// #5552, found in review of the ActorPhoneVerification fix. The refusal above uses a PHONE-KEYED
    /// existing account, which <c>FindByNameAsync</c> finds — so it passes over the shape that actually
    /// reached production: an account created before #5135 keeps an email-shaped <c>UserName</c> while
    /// holding the number in <c>PhoneNumber</c>, and is invisible to that lookup.
    ///
    /// Left unguarded, this door creates a SECOND account keyed by a number somebody already holds and
    /// signs the person into the new, empty one — the confirmed split of flowos-ops#1984, manufactured
    /// from a create path. Its sibling create door has asked <c>AccountPhoneConflictLookup</c> since
    /// #5403; this one never did.
    ///
    /// BOTH phases are asserted, and the confirm one is the point: phase 1 only spends the SMS, and a
    /// guard that stands only there is a courtesy, not an invariant — this is a separate POST and is
    /// reachable without it. The confirm request deliberately carries a nonsense code, which is what
    /// proves the refusal lands BEFORE the OTP is consumed.
    /// </summary>
    [Fact]
    public async Task PhoneHeldByAnEmailKeyedAccount_IsRefusedAtBothPhases_AndCreatesNothing()
    {
        const string existingEmail = "legacy-phone-holder@flowos.local";
        const string newEmail = "oauth-newcomer@flowos.local";

        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

            // Keyed by the number first, then renamed away from it — the only way to build the pre-#5135
            // shape through Identity, and what makes this account invisible to FindByNameAsync while it
            // still holds the number.
            var existing = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create(ValidPhone), existingEmail);
            var created = await userManager.CreateAsync(existing);
            Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));

            existing.UserName = existingEmail;
            existing.NormalizedUserName = existingEmail.ToUpperInvariant();
            existing.PhoneNumberConfirmed = true;
            var updated = await userManager.UpdateAsync(existing);
            Assert.True(updated.Succeeded, string.Join("; ", updated.Errors.Select(e => e.Description)));

            // The control for the whole test: the narrow lookup really does miss this account, so the
            // refusals below cannot be coming from the pre-existing guard.
            Assert.Null(await userManager.FindByNameAsync(AccountPhoneKey.Create(ValidPhone).Value));
        }

        using var client = NewClient();

        var sendRequest = new HttpRequestMessage(HttpMethod.Post, "/account/complete-phone-signup")
        {
            Content = new FormUrlEncodedContent(
            [
                new KeyValuePair<string, string>("PhoneNumber", ValidPhone),
                new KeyValuePair<string, string>("Email", string.Empty),
                new KeyValuePair<string, string>("ReturnUrl", "/feed"),
            ]),
        };
        sendRequest.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Google");
        sendRequest.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, "google-key-legacy-holder");
        sendRequest.Headers.Add(FakeExternalAuthHandler.EmailHeader, newEmail);
        sendRequest.Headers.Add(FakeExternalAuthHandler.NameHeader, "OAuth Newcomer");

        var sendResponse = await client.SendAsync(sendRequest);

        Assert.Equal(HttpStatusCode.Redirect, sendResponse.StatusCode);
        var sendLocation = sendResponse.Headers.Location?.OriginalString;
        Assert.NotNull(sendLocation);
        Assert.Contains("error=phone_held_by_another_sign_in", sendLocation);
        Assert.Null(_factory.FakeSender.LastSentText);

        var confirmRequest = new HttpRequestMessage(HttpMethod.Post, "/account/complete-phone-signup/confirm")
        {
            Content = new FormUrlEncodedContent(
            [
                new KeyValuePair<string, string>("PhoneNumber", ValidPhone),
                new KeyValuePair<string, string>("Code", "000000"),
                new KeyValuePair<string, string>("Email", string.Empty),
                new KeyValuePair<string, string>("ReturnUrl", "/feed"),
                new KeyValuePair<string, string>("FullName", "OAuth Newcomer"),
            ]),
        };
        confirmRequest.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Google");
        confirmRequest.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, "google-key-legacy-holder");
        confirmRequest.Headers.Add(FakeExternalAuthHandler.EmailHeader, newEmail);
        confirmRequest.Headers.Add(FakeExternalAuthHandler.NameHeader, "OAuth Newcomer");

        var confirmResponse = await client.SendAsync(confirmRequest);

        Assert.Equal(HttpStatusCode.Redirect, confirmResponse.StatusCode);
        var confirmLocation = confirmResponse.Headers.Location?.OriginalString;
        Assert.NotNull(confirmLocation);

        // NOT otp_incorrect — that would mean the door spent the code before asking the question.
        Assert.Contains("error=phone_held_by_another_sign_in", confirmLocation);

        using var after = _factory.Services.CreateScope();
        var users = after.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        Assert.Null(await users.FindByEmailAsync(newEmail));

        // The account that already held the number was not touched on the way past.
        var untouched = await users.FindByEmailAsync(existingEmail);
        Assert.NotNull(untouched);
        Assert.Equal(existingEmail, untouched!.UserName);
    }

    /// <summary>
    /// #5205. A provider that sends no name claim (Facebook today, Google depending on scopes) used to
    /// leave the endpoint falling back to <c>?? email</c>, and since <c>StudentProfile.Provision</c>
    /// refuses an empty display name that fallback was the only way the flow could finish — so the
    /// account ended up permanently named by its own EMAIL ADDRESS, which a studio roster renders.
    /// The name is asked for instead. Owner ruling 2026-09-06.
    /// </summary>
    [Fact]
    public async Task Confirm_WithNoNameFromTheProviderAndNoneTyped_RefusesAndDoesNotCreateTheAccount()
    {
        const string email = "no-name-claim-user@flowos.local";

        using var client = NewClient();

        var code = await ReachCodeStepWithoutANameClaimAsync(client, "google-key-5205-refuse", email);

        var refused = await PostConfirmAsync(client, "google-key-5205-refuse", email, code, fullName: string.Empty);

        Assert.Equal(HttpStatusCode.Redirect, refused.StatusCode);
        var location = refused.Headers.Location?.OriginalString;
        Assert.NotNull(location);
        Assert.StartsWith("/account/complete-phone-signup-form?phase=code", location);
        Assert.Contains("error=display_name_required", location);

        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            Assert.Null(await userManager.FindByEmailAsync(email));
        }

        // The refusal must not have SPENT the code: a missing name is the person's to fix on the spot,
        // and making them request a fresh SMS for it would be a worse door than the one being fixed.
        // This is also the control for the assertion above — it proves the account did not fail to exist
        // for some unrelated reason, because the same code creates it as soon as a name is supplied.
        var accepted = await PostConfirmAsync(client, "google-key-5205-refuse", email, code, fullName: "Оксана Литвин");

        Assert.Equal(HttpStatusCode.Redirect, accepted.StatusCode);
        Assert.Equal("/feed?fos_evt=signup_complete", accepted.Headers.Location?.OriginalString); // #11954 — a new account

        using var after = _factory.Services.CreateScope();
        var users = after.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await users.FindByEmailAsync(email);
        Assert.NotNull(user);

        var profiles = after.ServiceProvider.GetRequiredService<IStudentProfileRepository>();
        var profile = await profiles.FindByActorAsync(PlatformActorId.From(user!.Id), CancellationToken.None);
        Assert.NotNull(profile);

        // The whole defect, stated as an assertion: the name is what the person typed, and is not the
        // address in any form — neither the whole address (this site) nor its local part (#4375's).
        Assert.Equal("Оксана Литвин", profile!.DisplayName);
        Assert.NotEqual(email, profile.DisplayName);
        Assert.DoesNotContain("@", profile.DisplayName);
        Assert.NotEqual(email[..email.IndexOf('@')], profile.DisplayName);
    }

    /// <summary>
    /// #5205 review (Tesseract) — `display_name` is `character varying(200) NOT NULL`, and nothing
    /// between this public form and that column checked the length: a longer name passed the required
    /// check, reached `StudentProfile.Provision`, and died as a `DbUpdateException` — a 500 on an
    /// unauthenticated door. The field's `MaxLength` is a courtesy to a browser; this is the constraint.
    /// </summary>
    [Fact]
    public async Task Confirm_WithANameLongerThanTheColumn_RefusesInsteadOfFailingOnInsert()
    {
        const string email = "over-long-name@flowos.local";

        using var client = NewClient();

        var code = await ReachCodeStepWithoutANameClaimAsync(client, "google-key-5205-long", email);

        var refused = await PostConfirmAsync(client, "google-key-5205-long", email, code, new string('%', 201));

        Assert.Equal(HttpStatusCode.Redirect, refused.StatusCode);
        Assert.Contains("error=display_name_too_long", refused.Headers.Location?.OriginalString);

        using (var scope = _factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            Assert.Null(await users.FindByEmailAsync(email));
        }

        // The boundary, and the control: exactly 200 is accepted, so the refusal above is the LENGTH and
        // not the shape of the value, and the same unspent code still creates the account.
        var accepted = await PostConfirmAsync(client, "google-key-5205-long", email, code, new string('%', 200));

        Assert.Equal("/feed?fos_evt=signup_complete", accepted.Headers.Location?.OriginalString); // #11954 — a new account

        using var after = _factory.Services.CreateScope();
        var userManager = after.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await userManager.FindByEmailAsync(email);
        Assert.NotNull(user);

        var profiles = after.ServiceProvider.GetRequiredService<IStudentProfileRepository>();
        var profile = await profiles.FindByActorAsync(PlatformActorId.From(user!.Id), CancellationToken.None);
        Assert.Equal(200, profile!.DisplayName.Length);
    }

    /// <summary>
    /// #5205 — the provider's name is a PREFILL, not the stored value: what the person leaves in the
    /// field is what the account is named. Guards the field being decorative.
    /// </summary>
    [Fact]
    public async Task Confirm_TypedNameWins_OverTheProvidersOwnNameClaim()
    {
        const string email = "typed-name-wins@flowos.local";

        using var client = NewClient();

        var callback = new HttpRequestMessage(HttpMethod.Get, "/account/google-callback?returnUrl=%2Ffeed");
        callback.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Google");
        callback.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, "google-key-5205-typed");
        callback.Headers.Add(FakeExternalAuthHandler.EmailHeader, email);
        callback.Headers.Add(FakeExternalAuthHandler.NameHeader, "Provider Supplied Name");
        await client.SendAsync(callback);

        await CompletePhoneStepsAsync(
            client, "Google", "google-key-5205-typed", email, "Provider Supplied Name",
            formEmail: string.Empty, typedName: "Марія Ковальчук");

        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await users.FindByEmailAsync(email);
        Assert.NotNull(user);

        var profiles = scope.ServiceProvider.GetRequiredService<IStudentProfileRepository>();
        var profile = await profiles.FindByActorAsync(PlatformActorId.From(user!.Id), CancellationToken.None);
        Assert.NotNull(profile);
        Assert.Equal("Марія Ковальчук", profile!.DisplayName);
    }

    // Reaches the code step through a provider that sends NO name header, and returns the issued code.
    private async Task<string> ReachCodeStepWithoutANameClaimAsync(
        HttpClient client, string providerKey, string email)
    {
        var callback = new HttpRequestMessage(HttpMethod.Get, "/account/google-callback?returnUrl=%2Ffeed");
        callback.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Google");
        callback.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, providerKey);
        callback.Headers.Add(FakeExternalAuthHandler.EmailHeader, email);
        await client.SendAsync(callback);

        var phoneRequest = new HttpRequestMessage(HttpMethod.Post, "/account/complete-phone-signup")
        {
            Content = new FormUrlEncodedContent(
            [
                new KeyValuePair<string, string>("PhoneNumber", ValidPhone),
                new KeyValuePair<string, string>("Email", string.Empty),
                new KeyValuePair<string, string>("ReturnUrl", "/feed"),
            ]),
        };
        phoneRequest.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Google");
        phoneRequest.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, providerKey);
        phoneRequest.Headers.Add(FakeExternalAuthHandler.EmailHeader, email);

        var phoneResponse = await client.SendAsync(phoneRequest);
        Assert.Equal(HttpStatusCode.Redirect, phoneResponse.StatusCode);

        // No name claim, so nothing to prefill — and the redirect must not smuggle one in.
        var codeStep = phoneResponse.Headers.Location?.OriginalString;
        Assert.NotNull(codeStep);
        Assert.DoesNotContain("fullname=", codeStep);

        var issuedText = _factory.FakeSender.LastSentText;
        Assert.NotNull(issuedText);
        var code = System.Text.RegularExpressions.Regex.Match(issuedText!, @"\d{6}").Value;
        Assert.NotEmpty(code);
        return code;
    }

    private async Task<HttpResponseMessage> PostConfirmAsync(
        HttpClient client, string providerKey, string email, string code, string fullName)
    {
        var confirmRequest = new HttpRequestMessage(HttpMethod.Post, "/account/complete-phone-signup/confirm")
        {
            Content = new FormUrlEncodedContent(
            [
                new KeyValuePair<string, string>("PhoneNumber", ValidPhone),
                new KeyValuePair<string, string>("Code", code),
                new KeyValuePair<string, string>("Email", string.Empty),
                new KeyValuePair<string, string>("ReturnUrl", "/feed"),
                new KeyValuePair<string, string>("FullName", fullName),
            ]),
        };
        confirmRequest.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Google");
        confirmRequest.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, providerKey);
        confirmRequest.Headers.Add(FakeExternalAuthHandler.EmailHeader, email);

        return await client.SendAsync(confirmRequest);
    }

    /// <summary>
    /// #5143/DEC-117 — the two remaining steps every door above shares once it reaches the phone
    /// interstitial: send the number, read the code the fake SMS sender captured, confirm it. Asserts
    /// the two intermediate redirects along the way (phone step → code step → ReturnUrl) so a
    /// regression in either phase's redirect target fails here, not only in a phone-signup-specific test.
    /// </summary>
    /// <param name="headerEmail">
    /// The external login's own claim (<see cref="FakeExternalAuthHandler.EmailHeader"/>) — present on
    /// every door, since <see cref="FakeExternalAuthHandler"/> always carries it once a caller sets it.
    /// </param>
    /// <param name="formEmail">
    /// What the door itself puts in the form's hidden <c>Email</c> field: empty when the door already
    /// has it from the provider claim (Google, Facebook-with-email — the server re-derives it from
    /// <paramref name="headerEmail"/>'s claim instead), the typed value when Facebook withheld it and
    /// <c>HandleCompleteFacebookSignup</c> carried it through as a hidden field instead.
    /// </param>
    private async Task CompletePhoneStepsAsync(
        HttpClient client, string provider, string providerKey, string headerEmail, string name, string formEmail,
        string? typedName = null)
    {
        var phoneRequest = new HttpRequestMessage(HttpMethod.Post, "/account/complete-phone-signup")
        {
            Content = new FormUrlEncodedContent(
            [
                new KeyValuePair<string, string>("PhoneNumber", ValidPhone),
                new KeyValuePair<string, string>("Email", formEmail),
                new KeyValuePair<string, string>("ReturnUrl", "/feed"),
            ]),
        };
        phoneRequest.Headers.Add(FakeExternalAuthHandler.ProviderHeader, provider);
        phoneRequest.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, providerKey);
        phoneRequest.Headers.Add(FakeExternalAuthHandler.EmailHeader, headerEmail);
        phoneRequest.Headers.Add(FakeExternalAuthHandler.NameHeader, name);

        var phoneResponse = await client.SendAsync(phoneRequest);

        Assert.Equal(HttpStatusCode.Redirect, phoneResponse.StatusCode);
        var codeStepLocation = phoneResponse.Headers.Location?.OriginalString;
        Assert.NotNull(codeStepLocation);
        Assert.StartsWith("/account/complete-phone-signup-form?phase=code", codeStepLocation);
        // #11917 — the number is in no address; it rides the sealed cookie of the send.
        Assert.DoesNotContain("phone=", codeStepLocation);
        Assert.DoesNotContain(Uri.EscapeDataString(ValidPhone), codeStepLocation);
        Assert.Contains(phoneResponse.Headers.GetValues("Set-Cookie"), c => c.StartsWith("flowos_code_phone_phone-signup=", StringComparison.Ordinal));

        var issuedText = _factory.FakeSender.LastSentText;
        Assert.NotNull(issuedText);
        // The SMS body carries other words around the code; the code is the only run of six digits in it.
        var code = System.Text.RegularExpressions.Regex.Match(issuedText!, @"\d{6}").Value;
        Assert.NotEmpty(code);

        var confirmRequest = new HttpRequestMessage(HttpMethod.Post, "/account/complete-phone-signup/confirm")
        {
            Content = new FormUrlEncodedContent(
            [
                new KeyValuePair<string, string>("PhoneNumber", ValidPhone),
                new KeyValuePair<string, string>("Code", code),
                new KeyValuePair<string, string>("Email", formEmail),
                new KeyValuePair<string, string>("ReturnUrl", "/feed"),
                // #5205 — the code step asks for the name now, so the door posts one. Defaults to the
                // provider's own name because that is what the field is prefilled with.
                new KeyValuePair<string, string>("FullName", typedName ?? name),
            ]),
        };
        confirmRequest.Headers.Add(FakeExternalAuthHandler.ProviderHeader, provider);
        confirmRequest.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, providerKey);
        confirmRequest.Headers.Add(FakeExternalAuthHandler.EmailHeader, headerEmail);
        confirmRequest.Headers.Add(FakeExternalAuthHandler.NameHeader, name);

        var confirmResponse = await client.SendAsync(confirmRequest);

        // #11954 — the account was created here, so its first screen carries the signup_complete marker.
        Assert.Equal(HttpStatusCode.Redirect, confirmResponse.StatusCode);
        Assert.Equal("/feed?fos_evt=signup_complete", confirmResponse.Headers.Location?.OriginalString);
    }

    private async Task AssertProvisionedAsStudentAsync(string email, string expectedPhone)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = await userManager.FindByEmailAsync(email);
        Assert.NotNull(user);

        // The regression: a Student, never a studio owner.
        Assert.Null(user!.TenantId);
        Assert.True(await userManager.IsInRoleAsync(user, FlowOSRoles.Student));

        // #4821 — the whole point of the interstitial: the account never exists without a phone.
        // #5143/DEC-117 — and now never exists without it being CONFIRMED, either: the confirm step
        // only creates the account once the SMS code has verified this exact number.
        Assert.Equal(expectedPhone, user.PhoneNumber);
        Assert.True(user.PhoneNumberConfirmed);
        Assert.Equal((3, 2), (user.AcceptedTermsVersion, user.AcceptedPolicyVersion));

        var profiles = scope.ServiceProvider.GetRequiredService<IStudentProfileRepository>();
        var profile = await profiles.FindByActorAsync(PlatformActorId.From(user.Id), CancellationToken.None);
        Assert.NotNull(profile);

        // No tenant should exist at all — provisioning never went through the studio path.
        var platform = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        Assert.Equal(0, await platform.Tenants.CountAsync());
    }
}

public sealed class SocialSignupWebFactory : WebApplicationFactory<Program>
{
    private readonly string _keyRoot =
        Path.Combine(Path.GetTempPath(), "flowos-social-signup-tests", Guid.NewGuid().ToString("N"));

    private readonly string _platformDbName = "platform-" + Guid.NewGuid().ToString("N");
    private readonly string _relationshipsDbName = "relationships-" + Guid.NewGuid().ToString("N");

    public FakeSmsSender FakeSender { get; } = new();

    // PlatformDbContext and RelationshipsDbContext both bind the "Platform" connection string in
    // production; a Google/Facebook new-account callback writes the Identity user (Platform) and the
    // StudentProfile (Relationships), so both must run on EF in-memory. No container required.
    private static readonly Dictionary<string, string?> FakeConnectionStrings = new()
    {
        ["ConnectionStrings:Platform"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Attendance"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Booking"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:CRM"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:ContentHub"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Gamification"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Integrations"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:LearningPaths"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Memberships"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Notifications"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Payments"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Relationships"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Scheduling"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Shop"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Telegram"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(FakeConnectionStrings));

        builder.ConfigureTestServices(services =>
        {
            // This host has no ContentHub database; the resolver over it is covered by the booking door tests.
            services.RemoveAll<FlowOS.Web.Booking.IPlatformConsentResolver>();
            services.AddSingleton<FlowOS.Web.Booking.IPlatformConsentResolver, EditionsInForce>();
            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(_keyRoot, "dp-keys")))
                .SetApplicationName("FlowOS");

            ReplaceWithInMemory<PlatformDbContext>(services, _platformDbName);
            ReplaceWithInMemory<RelationshipsDbContext>(services, _relationshipsDbName);

            // Point Identity's external-login cookie scheme at the fake handler so a completed
            // external login can be presented via request headers (see FakeExternalAuthHandler).
            services.AddTransient<FakeExternalAuthHandler>();
            services.PostConfigure<AuthenticationOptions>(options =>
            {
                if (options.SchemeMap.TryGetValue(IdentityConstants.ExternalScheme, out var scheme))
                    scheme.HandlerType = typeof(FakeExternalAuthHandler);
            });

            // #5143/DEC-117 — TurboSmsSender is unconfigured in the test environment (no
            // TurboSms__ApiKey), and the phone step now sends a real OTP before the account exists.
            // Swapped for the same fake PhoneVerificationConfirmFlowTests uses, for the same reason:
            // a fake, not a mock, at this HTTP-boundary port.
            var smsDescriptors = services.Where(d => d.ServiceType == typeof(ISmsSender)).ToList();
            foreach (var descriptor in smsDescriptors)
                services.Remove(descriptor);
            services.AddSingleton<ISmsSender>(FakeSender);
        });
    }

    private static void ReplaceWithInMemory<TContext>(IServiceCollection services, string databaseName)
        where TContext : DbContext
    {
        var descriptors = services
            .Where(d => d.ServiceType == typeof(TContext)
                        || (d.ServiceType.IsGenericType
                            && d.ServiceType.GetGenericArguments() is [var arg]
                            && arg == typeof(TContext)))
            .ToList();
        foreach (var descriptor in descriptors)
            services.Remove(descriptor);

        var inMemoryProvider = new ServiceCollection()
            .AddEntityFrameworkInMemoryDatabase()
            .BuildServiceProvider();
        services.AddDbContext<TContext>(options => options
            .UseInMemoryDatabase(databaseName)
            .UseInternalServiceProvider(inMemoryProvider));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_keyRoot))
            Directory.Delete(_keyRoot, recursive: true);
    }
}
