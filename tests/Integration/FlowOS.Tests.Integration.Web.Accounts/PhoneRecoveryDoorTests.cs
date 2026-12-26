// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Web.Telegram;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.DataProtection;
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
/// #5225 / DEC-120 — recovery for an account whose ONLY authenticator was a Telegram binding.
///
/// The scenario the issue is actually about, and the reason a lesser test would prove nothing: the
/// account has **no password, no confirmed email and no external login**. Every other door in this
/// funnel needs one of those three, so for this person "sign in through a reserve authenticator" has
/// nothing to sign in through — which is exactly the residual risk DEC-116 (ruling 3 is DEC-117's) named and left open. The
/// first test below therefore builds that account deliberately (`CreateAsync` with no password) rather
/// than a convenient one, because an account that happens to carry a password would recover through a
/// path this change did not add.
/// </summary>
public sealed class PhoneRecoveryDoorTests : IClassFixture<PhoneRecoveryWebFactory>
{
    private readonly PhoneRecoveryWebFactory _factory;

    public PhoneRecoveryDoorTests(PhoneRecoveryWebFactory factory)
    {
        _factory = factory;
        _factory.Sms.Sent.Clear();
        _factory.Telegram.Sent.Clear();
        _factory.Telegram.FailSends = false;
        _factory.Telegram.IsConfigured = true;
        _factory.TelegramBindings.Bindings.Clear();
        _factory.Clock.FixedNow = null;
        _factory.Deferred.Clear();
    }

    // The regression this task exists for.
    [Fact]
    public async Task AnAccountWithNoPasswordNoEmailAndNoSocialLogin_RecoversAccessWithAnSmsCode()
    {
        var key = AccountPhoneKey.Create("+380671234501");
        await CreateTelegramOnlyAccountAsync(key);

        using var client = NewClient();

        var sendResponse = await PostAsync(client, "/account/forgot-password/phone", ("PhoneNumber", key.Value));
        await _factory.DrainDeferredAsync();
        Assert.Equal(HttpStatusCode.Redirect, sendResponse.StatusCode);
        Assert.Contains("phase=code", sendResponse.Headers.Location!.OriginalString);

        var code = SoleCodeSentTo(key);

        var confirmResponse = await PostAsync(client, "/account/forgot-password/phone/confirm",
            ("PhoneNumber", key.Value), ("Code", code));

        Assert.Equal(HttpStatusCode.Redirect, confirmResponse.StatusCode);
        // Signed in, not merely "not refused": the door sets the Identity cookie, and the destination
        // carries no error. Asserting only the absence of `error=` would also pass for a door that
        // redirected somewhere harmless without authenticating anyone.
        Assert.DoesNotContain("error=", confirmResponse.Headers.Location!.OriginalString);
        Assert.Contains(confirmResponse.Headers.GetValues("Set-Cookie"),
            cookie => cookie.StartsWith(".AspNetCore.Identity.Application", StringComparison.Ordinal));
    }

    // Control, and the one that makes the test above mean something: the SAME door, the SAME shape of
    // request, a code that is simply wrong — must not sign anyone in. Without this, a door that signed
    // in on any input at all would pass the regression test.
    [Fact]
    public async Task TheSameAccount_WithAWrongCode_IsRefusedAndNotSignedIn()
    {
        var key = AccountPhoneKey.Create("+380671234502");
        await CreateTelegramOnlyAccountAsync(key);

        using var client = NewClient();
        await PostAsync(client, "/account/forgot-password/phone", ("PhoneNumber", key.Value));
        await _factory.DrainDeferredAsync();

        var response = await PostAsync(client, "/account/forgot-password/phone/confirm",
            ("PhoneNumber", key.Value), ("Code", "000000"));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("error=recovery_code_invalid", response.Headers.Location!.OriginalString);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    // Anti-enumeration, send half (DEC-120, inherited from this door's ratified email behaviour): an
    // unregistered number gets the identical answer — and no SMS is bought for it.
    [Fact]
    public async Task AnUnregisteredNumber_ReachesTheSameCodeStep_AndNoMessageIsSent()
    {
        var registered = AccountPhoneKey.Create("+380671234503");
        await CreateTelegramOnlyAccountAsync(registered);
        var unregistered = AccountPhoneKey.Create("+380679999999");

        using var client = NewClient();

        var registeredResponse = await PostAsync(client, "/account/forgot-password/phone", ("PhoneNumber", registered.Value));
        await _factory.DrainDeferredAsync();
        var unregisteredResponse = await PostAsync(client, "/account/forgot-password/phone", ("PhoneNumber", unregistered.Value));
        await _factory.DrainDeferredAsync();

        // Same status and same destination shape — only the echoed number differs, which the caller
        // supplied and therefore already knew.
        Assert.Equal(registeredResponse.StatusCode, unregisteredResponse.StatusCode);
        Assert.Contains("phase=code", unregisteredResponse.Headers.Location!.OriginalString);
        Assert.DoesNotContain("error=", unregisteredResponse.Headers.Location!.OriginalString);

        // …and the part a redirect cannot show: nothing was sent to the number nobody registered.
        Assert.DoesNotContain(_factory.Sms.Sent, m => m.To == unregistered.Value);
        Assert.Contains(_factory.Sms.Sent, m => m.To == registered.Value);
    }

    // Anti-enumeration, verify half — the reason every OTP failure collapses to ONE code. "No account
    // for this number" (`auth.phone_otp_not_found`, since nothing was ever sent) and "wrong code for a
    // real account" (`auth.phone_otp_incorrect`) are different domain errors, and rendering them
    // differently would make this form an oracle for which numbers are registered. This asserts the two
    // answers are byte-for-byte identical.
    // #5249 — the anti-enumeration answer collapses the BODY; this collapses the TIME. Measured from
    // outside staging before the fix, on the email twin of this door: a median of 0.53s for a registered
    // identifier against 0.16s for an unregistered one over seven interleaved pairs, with no reading of
    // either set inside the other's range. The existence bit survived in the latency of a door whose
    // entire purpose is to refuse that question.
    //
    // Asserted as SHAPE, never as a duration: a timing assertion in a test suite measures the build
    // agent, not the door. What the door must do is finish its response having touched neither the
    // binding repository nor a provider — so a registered and an unregistered number differ by the one
    // lookup they BOTH perform, and nothing else. The drain is the control that keeps this from passing
    // on a door that simply stopped sending.
    [Fact]
    public async Task TheSendHappensAfterTheResponse_SoBothNumbersCostTheSameLookupAndNothingMore()
    {
        var key = AccountPhoneKey.Create("+380671234512");
        await CreateTelegramOnlyAccountAsync(key);

        using var client = NewClient();
        var response = await PostAsync(client, "/account/forgot-password/phone", ("PhoneNumber", key.Value));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Empty(_factory.Sms.Sent);
        Assert.Empty(_factory.Telegram.Sent);
        Assert.Equal(1, _factory.Deferred.PendingCount);

        await _factory.DrainDeferredAsync();
        Assert.Contains(_factory.Sms.Sent, m => m.To == key.Value);
    }

    [Fact]
    public async Task AWrongCodeAndAnUnregisteredNumber_AreIndistinguishable()
    {
        var registered = AccountPhoneKey.Create("+380671234504");
        await CreateTelegramOnlyAccountAsync(registered);
        var unregistered = AccountPhoneKey.Create("+380679999998");

        using var client = NewClient();
        await PostAsync(client, "/account/forgot-password/phone", ("PhoneNumber", registered.Value));
        await _factory.DrainDeferredAsync();

        var wrongCode = await PostAsync(client, "/account/forgot-password/phone/confirm",
            ("PhoneNumber", registered.Value), ("Code", "000000"));
        var noAccount = await PostAsync(client, "/account/forgot-password/phone/confirm",
            ("PhoneNumber", unregistered.Value), ("Code", "000000"));

        Assert.Equal(wrongCode.StatusCode, noAccount.StatusCode);

        // Compared with the echoed phone removed: it is the caller's own input, so it is not a signal,
        // and leaving it in would make two identical answers look different.
        Assert.Equal(
            WithoutPhone(wrongCode.Headers.Location!.OriginalString),
            WithoutPhone(noAccount.Headers.Location!.OriginalString));
    }

    // #5290/DEC-122 (channel order reversed by DEC-152) — the case this task exists for: an account the Telegram door already bound
    // recovers through that binding instead of an SMS. The control is the FIRST test in this file
    // (`AnAccountWithNoPasswordNoEmailAndNoSocialLogin_RecoversAccessWithAnSmsCode`), which builds the
    // identical account shape with no binding and still gets an SMS — so this test proves the CHOICE,
    // not merely that recovery works.
    [Fact]
    public async Task AnAccountWithAnActiveTelegramBinding_RecoversViaTelegram_WithoutAnSmsBeingSent()
    {
        var key = AccountPhoneKey.Create("+380671234506");
        var chatId = await CreateTelegramOnlyAccountWithActiveBindingAsync(key);

        using var client = NewClient();

        var sendResponse = await PostAsync(client, "/account/forgot-password/phone", ("PhoneNumber", key.Value));
        await _factory.DrainDeferredAsync();
        Assert.Equal(HttpStatusCode.Redirect, sendResponse.StatusCode);
        Assert.Contains("phase=code", sendResponse.Headers.Location!.OriginalString);

        Assert.Empty(_factory.Sms.Sent);
        var message = Assert.Single(_factory.Telegram.Sent, m => m.ChatId == chatId);
        var code = Regex.Match(message.Text, @"\d{6}");
        Assert.True(code.Success, $"No code found in the Telegram message: {message.Text}");

        var confirmResponse = await PostAsync(client, "/account/forgot-password/phone/confirm",
            ("PhoneNumber", key.Value), ("Code", code.Value));

        Assert.Equal(HttpStatusCode.Redirect, confirmResponse.StatusCode);
        Assert.DoesNotContain("error=", confirmResponse.Headers.Location!.OriginalString);
        Assert.Contains(confirmResponse.Headers.GetValues("Set-Cookie"),
            cookie => cookie.StartsWith(".AspNetCore.Identity.Application", StringComparison.Ordinal));
    }

    // Found in review of #5290: a binding proves the account HAS a working Telegram account, but not
    // that the platform bot can reach it right now (unconfigured stand, transient API failure — exactly
    // the shape IPlatformTelegramBotSender already reports rather than throws). Before this test, that
    // case sent nothing on any channel — a silent regression for the exact population DEC-120 already
    // served with SMS. DEC-122 ruling 3 forbids this same fallback on the SIGN-IN door, but for a reason
    // that does not hold here: there the failure (no Telegram account at all) is invisible to the
    // server, so a silent switch strands people who never chose SMS. Here the binding already proves
    // Telegram works for this person; only the bot's own reachability is in question, and recovery has
    // no visible choice to protect in the first place (DEC-120 ruling 3 — one door, one field).
    [Fact]
    public async Task WhenTheTelegramSendFails_TheDoorFallsBackToSms()
    {
        var key = AccountPhoneKey.Create("+380671234509");
        await CreateTelegramOnlyAccountWithActiveBindingAsync(key);
        _factory.Telegram.FailSends = true;

        using var client = NewClient();
        var sendResponse = await PostAsync(client, "/account/forgot-password/phone", ("PhoneNumber", key.Value));
        await _factory.DrainDeferredAsync();

        Assert.Equal(HttpStatusCode.Redirect, sendResponse.StatusCode);
        Assert.Contains("phase=code", sendResponse.Headers.Location!.OriginalString);
        Assert.Empty(_factory.Telegram.Sent);

        var code = SoleCodeSentTo(key);
        var confirmResponse = await PostAsync(client, "/account/forgot-password/phone/confirm",
            ("PhoneNumber", key.Value), ("Code", code));

        Assert.Contains(confirmResponse.Headers.GetValues("Set-Cookie"),
            cookie => cookie.StartsWith(".AspNetCore.Identity.Application", StringComparison.Ordinal));
    }

    // #5297 — the dominant real-world shape of "Telegram doesn't work": the platform bot has no token
    // at all, which is a synchronous no-op with no I/O, unlike an actual send failure. Checked BEFORE
    // issuing anything (mirrors ISmsSender.IsConfigured, already checked before minting an SMS code) —
    // `CapturingTelegramBotSender.SendAsync` itself asserts it is never called when unconfigured, so
    // this also proves no orphaned Telegram code is issued for the race #5297 exists to close.
    [Fact]
    public async Task WhenTheTelegramBotIsUnconfigured_TheDoorGoesStraightToSmsWithoutIssuingATelegramCode()
    {
        var key = AccountPhoneKey.Create("+380671234510");
        await CreateTelegramOnlyAccountWithActiveBindingAsync(key);
        _factory.Telegram.IsConfigured = false;

        using var client = NewClient();
        var sendResponse = await PostAsync(client, "/account/forgot-password/phone", ("PhoneNumber", key.Value));
        await _factory.DrainDeferredAsync();

        Assert.Equal(HttpStatusCode.Redirect, sendResponse.StatusCode);
        Assert.Empty(_factory.Telegram.Sent);
        Assert.Single(_factory.Sms.Sent, m => m.To == key.Value);

        var confirmResponse = await PostAsync(client, "/account/forgot-password/phone/confirm",
            ("PhoneNumber", key.Value), ("Code", SoleCodeSentTo(key)));

        Assert.Contains(confirmResponse.Headers.GetValues("Set-Cookie"),
            cookie => cookie.StartsWith(".AspNetCore.Identity.Application", StringComparison.Ordinal));
    }

    // The regression THIS task exists for (#5299), and the residual case #5297 deliberately left open:
    // a genuine send failure, not the unconfigured-bot shortcut the previous test closes off. The clock
    // is frozen so both codes would share a CreatedAtUtc exactly — the tie that made FindLatestAsync's
    // random-Guid tiebreak decide which code verifies — rather than hoping two real GetUtcNow() calls
    // land in the same tick.
    //
    // Asserting the COUNT is the point, and it is what the earlier version of this test could not do:
    // while a second code existed, the only property that held regardless of which one the tiebreak
    // picked was "the request answers with one of two legitimate outcomes", which is also true of a door
    // that refuses the person's real code. Now the count settles it — there is nothing to tiebreak —
    // and the identity assertion says WHICH code that one row is, so a door that texted a fresh code
    // while leaving the Telegram one behind would fail here rather than pass on an accident of ordering.
    [Fact]
    public async Task WhenTheTelegramSendFails_TheSmsCarriesTheCodeAlreadyIssued_AndNoSecondCodeIsMinted()
    {
        var key = AccountPhoneKey.Create("+380671234511");
        await CreateTelegramOnlyAccountWithActiveBindingAsync(key);
        _factory.Telegram.FailSends = true;
        _factory.Clock.FixedNow = DateTimeOffset.UtcNow;

        using var client = NewClient();
        await PostAsync(client, "/account/forgot-password/phone", ("PhoneNumber", key.Value));
        await _factory.DrainDeferredAsync();

        var stored = Assert.Single(StoredCodesFor(key));
        var texted = SoleCodeSentTo(key);
        Assert.Equal(stored.Code, texted);

        // And the delivered code is the one that actually gets the person in — the count above says two
        // codes cannot compete, this says the surviving one is redeemable rather than merely alone.
        var confirmResponse = await PostAsync(client, "/account/forgot-password/phone/confirm",
            ("PhoneNumber", key.Value), ("Code", texted));

        Assert.Equal(HttpStatusCode.Redirect, confirmResponse.StatusCode);
        Assert.DoesNotContain("error=", confirmResponse.Headers.Location!.OriginalString);
        Assert.Contains(confirmResponse.Headers.GetValues("Set-Cookie"),
            cookie => cookie.StartsWith(".AspNetCore.Identity.Application", StringComparison.Ordinal));
    }

    // Anti-enumeration across the CHANNEL choice itself: a number with an active binding, a number with
    // none, and a number nobody registered must all reach the same step through the same door response
    // — the redirect must not leak which channel (or whether any) was chosen.
    [Fact]
    public async Task TheDoorResponse_IsIdentical_WhetherTheAccountHasABindingOrNot_OrDoesNotExist()
    {
        var withBinding = AccountPhoneKey.Create("+380671234507");
        await CreateTelegramOnlyAccountWithActiveBindingAsync(withBinding);
        var withoutBinding = AccountPhoneKey.Create("+380671234508");
        await CreateTelegramOnlyAccountAsync(withoutBinding);
        var unregistered = AccountPhoneKey.Create("+380679999997");

        using var client = NewClient();

        var bindingResponse = await PostAsync(client, "/account/forgot-password/phone", ("PhoneNumber", withBinding.Value));
        await _factory.DrainDeferredAsync();
        var noBindingResponse = await PostAsync(client, "/account/forgot-password/phone", ("PhoneNumber", withoutBinding.Value));
        await _factory.DrainDeferredAsync();
        var unregisteredResponse = await PostAsync(client, "/account/forgot-password/phone", ("PhoneNumber", unregistered.Value));
        await _factory.DrainDeferredAsync();

        Assert.Equal(bindingResponse.StatusCode, noBindingResponse.StatusCode);
        Assert.Equal(bindingResponse.StatusCode, unregisteredResponse.StatusCode);
        Assert.Equal(WithoutPhone(bindingResponse.Headers.Location!.OriginalString),
            WithoutPhone(noBindingResponse.Headers.Location!.OriginalString));
        Assert.Equal(WithoutPhone(bindingResponse.Headers.Location!.OriginalString),
            WithoutPhone(unregisteredResponse.Headers.Location!.OriginalString));

        // …and the part the redirect cannot show: exactly one message went out per real account, on the
        // channel that account actually has, and nothing at all for the number nobody registered.
        Assert.Single(_factory.Telegram.Sent);
        Assert.Single(_factory.Sms.Sent, m => m.To == withoutBinding.Value);
        Assert.DoesNotContain(_factory.Sms.Sent, m => m.To == withBinding.Value);
        Assert.DoesNotContain(_factory.Sms.Sent, m => m.To == unregistered.Value);
    }

    // Recovery unlocks the account; it must never move the key (DEC-116's invariant, restated by
    // DEC-120). A green sign-in above would still be a defect if the number changed on the way through.
    [Fact]
    public async Task RecoveringDoesNotChangeTheAccountsPhoneNumber()
    {
        var key = AccountPhoneKey.Create("+380671234505");
        await CreateTelegramOnlyAccountAsync(key);

        using var client = NewClient();
        await PostAsync(client, "/account/forgot-password/phone", ("PhoneNumber", key.Value));
        await _factory.DrainDeferredAsync();
        var recovered = await PostAsync(client, "/account/forgot-password/phone/confirm",
            ("PhoneNumber", key.Value), ("Code", SoleCodeSentTo(key)));

        // The recovery must have SUCCEEDED before "the number did not change" means anything — a door
        // that signed nobody in would leave the number equally unchanged and pass the assertion below
        // for the wrong reason. Caught by mutation: with the sign-in disabled this test stayed green
        // until this line was added.
        Assert.Contains(recovered.Headers.GetValues("Set-Cookie"),
            cookie => cookie.StartsWith(".AspNetCore.Identity.Application", StringComparison.Ordinal));

        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await users.FindByNameAsync(key.Value);

        Assert.NotNull(user);
        Assert.Equal(key.Value, user!.UserName);
    }

    // A malformed number IS reported, unlike everything else on this door — it says nothing about which
    // accounts exist, and silence would leave a typo waiting for a code that was never coming.
    [Fact]
    public async Task AMalformedNumber_IsTold_RatherThanSilentlyAdvanced()
    {
        using var client = NewClient();

        var response = await PostAsync(client, "/account/forgot-password/phone", ("PhoneNumber", "not-a-number"));
        await _factory.DrainDeferredAsync();

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("error=phone_number_invalid", response.Headers.Location!.OriginalString);
        Assert.DoesNotContain("phase=code", response.Headers.Location!.OriginalString);
        Assert.Empty(_factory.Sms.Sent);
    }

    // Found in review of #5237 (Tesseract), reshaped by #11917. The code step used to render "we sent a code to {0}" from the
    // `?phone=` query parameter, so a crafted link put whatever its author wrote onto an auth surface in the product's own
    // styling, and an honest one wrote the number into history, logs and the Referer. The number now rides the sealed cookie of
    // the send, so the address is not read at all: a crafted `?phone=` shows nothing, and the honest step is the one the send's
    // own cookie opens.
    //
    // Both halves read the response HTML-DECODED: static SSR emits this page's text as numeric character references, so a raw
    // substring search finds neither the injected prose nor an honest number and the first assertion would pass for the wrong
    // reason. The second half is the control — the same page with the real cookie must still render the number and the confirm form.
    [Fact]
    public async Task TheCodeStep_RendersTheNumberOfTheSendsCookie_NeverTheAddress()
    {
        using var client = NewClient();
        const string Injected = "call 0-800-000-000 to confirm";
        const string ConfirmForm = "/account/forgot-password/phone/confirm";

        var crafted = WebUtility.HtmlDecode(await client.GetStringAsync(
            $"/account/forgot-password?method=phone&phase=code&phone={Uri.EscapeDataString($"+380 67 000 — {Injected}")}"));

        Assert.DoesNotContain(Injected, crafted, StringComparison.Ordinal);
        Assert.DoesNotContain(ConfirmForm, crafted, StringComparison.Ordinal);

        var legitimate = AccountPhoneKey.Create("+380671234599");
        var send = await PostAsync(client, "/account/forgot-password/phone", ("PhoneNumber", legitimate.Value));
        Assert.DoesNotContain("phone=", send.Headers.Location!.OriginalString, StringComparison.Ordinal);
        Assert.DoesNotContain("380671234599", send.Headers.Location.OriginalString, StringComparison.Ordinal);

        using var codeStep = new HttpRequestMessage(HttpMethod.Get, send.Headers.Location.OriginalString);
        codeStep.Headers.Add("Cookie", string.Join("; ", send.Headers.GetValues("Set-Cookie").Select(c => c[..c.IndexOf(';')])));
        var honest = WebUtility.HtmlDecode(await (await client.SendAsync(codeStep)).Content.ReadAsStringAsync());

        Assert.Contains(legitimate.Value, honest, StringComparison.Ordinal);
        Assert.Contains(ConfirmForm, honest, StringComparison.Ordinal);
    }

    /// #5299 — what the door PERSISTED, which is the half neither the SMS fake nor the redirect can
    /// show: a second, undelivered code is invisible from outside until it wins a tiebreak and refuses
    /// somebody. Filtered client-side deliberately — the assertion is about how many rows exist for this
    /// phone, so it must not depend on the value converter translating a predicate over the key.
    private IReadOnlyList<PhoneVerificationCode> StoredCodesFor(AccountPhoneKey key)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();

        return db.PhoneVerificationCodes.AsNoTracking().AsEnumerable()
            .Where(c => c.Phone.Value == key.Value)
            .ToList();
    }

    private static string WithoutPhone(string location) =>
        Regex.Replace(location, @"[?&]phone=[^&]*", string.Empty);

    private string SoleCodeSentTo(AccountPhoneKey key)
    {
        var message = Assert.Single(_factory.Sms.Sent, m => m.To == key.Value);
        var match = Regex.Match(message.Text, @"\d{4,8}");
        Assert.True(match.Success, $"No code found in the message body: {message.Text}");
        return match.Value;
    }

    /// Each test arrives from its own address. The two OTP doors are IP-partitioned (5 sends per 15
    /// minutes — each permit is an SMS FlowOS pays for), and a whole suite sharing one address burns
    /// that budget: the fifth send 429s and every later assertion measures the rate limiter instead of
    /// the door. Deliberately NOT solved by switching the limiter off in config — leaving it ON means
    /// these tests run against the same protection production has, and a distinct caller per test is
    /// what real callers are anyway. `CF-Connecting-IP` is the header `ResolveClientIp` reads first.
    private HttpClient NewClient()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("CF-Connecting-IP", $"203.0.113.{Interlocked.Increment(ref _callerSeed) % 250 + 1}");
        return client;
    }

    private static int _callerSeed;

    private static Task<HttpResponseMessage> PostAsync(
        HttpClient client, string path, params (string Key, string Value)[] fields) =>
        client.PostAsync(path, new FormUrlEncodedContent(
            fields.Select(f => new KeyValuePair<string, string>(f.Key, f.Value))));

    /// The account this whole task is about: created with no password at all, no confirmed email and no
    /// external login — the shape `TelegramSignInRegistration` produces.
    private async Task CreateTelegramOnlyAccountAsync(AccountPhoneKey key)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = FlowOSUser.CreatePlatformUser(key);
        user.PhoneNumberConfirmed = true;

        var created = await users.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));

        // The premise, asserted rather than assumed: if any of these three were present the recovery
        // below would not be proving what this file claims.
        var stored = await users.FindByNameAsync(key.Value);
        Assert.NotNull(stored);
        Assert.False(await users.HasPasswordAsync(stored!));
        Assert.Null(stored!.Email);
        Assert.Empty(await users.GetLoginsAsync(stored));
    }

    /// The other shape this task is about: the account `TelegramSignInRegistration` actually produces —
    /// Telegram-only, AND carrying the `PlatformTelegramBinding` that door issues in the same operation.
    /// Built through the repository/aggregate the same way production code would, not by poking the
    /// DbContext, so a change to `Issue`/`Activate`'s invariants would fail this seed too.
    private async Task<long> CreateTelegramOnlyAccountWithActiveBindingAsync(AccountPhoneKey key)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = FlowOSUser.CreatePlatformUser(key);
        user.PhoneNumberConfirmed = true;
        var created = await users.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));

        var bindings = scope.ServiceProvider.GetRequiredService<IPlatformTelegramBindingRepository>();
        var now = DateTimeOffset.UtcNow;
        var chatId = Interlocked.Increment(ref _chatIdSeed);
        var binding = PlatformTelegramBinding.Issue(PlatformActorId.From(user.Id), $"code-{chatId}", now);
        binding.Activate(telegramUserId: chatId, telegramChatId: chatId, now);
        await bindings.AddAsync(binding, CancellationToken.None);
        await bindings.SaveChangesAsync(CancellationToken.None);

        return chatId;
    }

    private static int _chatIdSeed;
}

/// <summary>
/// Mirrors <c>AccountKeyWebFactory</c>'s in-memory Platform store and adds the one substitution these
/// tests need: a capturing <see cref="ISmsSender"/>, so the code the person would receive can be read
/// back and posted to the second phase. Copied rather than derived because that factory is sealed;
/// unsealing a factory five other suites depend on is a wider change than this task should make.
/// </summary>
public sealed class PhoneRecoveryWebFactory : WebApplicationFactory<Program>
{
    private readonly string _platformDbName = "platform-recovery-" + Guid.NewGuid().ToString("N");

    public CapturingSmsSender Sms { get; } = new();
    public CapturingTelegramBotSender Telegram { get; } = new();
    public FakePlatformTelegramBindingRepository TelegramBindings { get; } = new();
    public SwitchableTimeProvider Clock { get; } = new();
    public RecordingDeferredWork Deferred { get; } = new();
    public CapturingEmailSender Email { get; } = new();

    /// Runs everything the door deferred, exactly where the real queue would have run it — after the
    /// response. Holding the work instead of running it inline is what lets these tests assert BOTH
    /// halves without timing anything: that the response was written with no send behind it, and that
    /// the send still happens.
    public async Task DrainDeferredAsync()
    {
        using var scope = Services.CreateScope();
        await Deferred.RunAllAsync(scope.ServiceProvider, CancellationToken.None);
    }

    private static readonly Dictionary<string, string?> FakeConnectionStrings =
        new[]
        {
            "Platform", "Attendance", "Booking", "CRM", "ContentHub", "Gamification", "Integrations",
            "LearningPaths", "Memberships", "Notifications", "Payments", "Scheduling", "Shop", "Telegram"
        }.ToDictionary(
            module => $"ConnectionStrings:{module}",
            _ => (string?)"Host=localhost;Database=test;Username=flowos;Password=flowos_dev");

    private static void SwapForInMemory<TContext>(
        IServiceCollection services, IServiceProvider inMemoryProvider, string dbNameSeed)
        where TContext : DbContext
    {
        foreach (var descriptor in services
                     .Where(d => d.ServiceType == typeof(TContext)
                                 || (d.ServiceType.IsGenericType
                                     && d.ServiceType.GetGenericArguments() is [var arg]
                                     && arg == typeof(TContext)))
                     .ToList())
            services.Remove(descriptor);

        services.AddDbContext<TContext>(options => options
            .UseInMemoryDatabase($"{dbNameSeed}-{typeof(TContext).Name}")
            .UseInternalServiceProvider(inMemoryProvider));
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(FakeConnectionStrings));

        builder.ConfigureTestServices(services =>
        {
            // This host has no ContentHub database; the resolver over it is covered by the booking door tests.
            services.RemoveAll<FlowOS.Web.Booking.IPlatformConsentResolver>();
            services.AddSingleton<FlowOS.Web.Booking.IPlatformConsentResolver, EditionsInForce>();
            var inMemoryProvider = new ServiceCollection()
                .AddEntityFrameworkInMemoryDatabase()
                .BuildServiceProvider();

            SwapForInMemory<PlatformDbContext>(services, inMemoryProvider, _platformDbName);

            // #5236 — Relationships too, and NOT because this suite touches student profiles. A
            // registration that actually SUCCEEDS runs on past account creation into
            // `ActivateStudentFacetHandler`, which writes through `RelationshipsDbContext`; with only
            // Platform swapped, that context opened a real Npgsql connection against the deliberately
            // fake connection string above. The failure surfaces as EF's `ConnectionString property has
            // not been initialized`, which reads as a broken test host rather than as "the door reaches
            // one module further than you replaced". `AccountKeyWebFactory` never hit it because its own
            // tests stop at identity.
            SwapForInMemory<RelationshipsDbContext>(services, inMemoryProvider, _platformDbName);

            services.RemoveAll<ISmsSender>();
            services.AddSingleton<ISmsSender>(Sms);

            // DEC-365 — unconfigured by default, so every test that predates the claim letter still meets the transport it always met (none); the claim tests
            // switch it on.
            services.RemoveAll<FlowOS.Modules.Notifications.Application.IEmailSender>();
            services.AddSingleton<FlowOS.Modules.Notifications.Application.IEmailSender>(Email);

            // #5249 — the door hands its whole send (binding lookup, Telegram, SMS fallback) to
            // IDeferredWork so the response's DURATION stops answering "does this number have an
            // account". Held here rather than run, so a test can see what the REQUEST did apart from
            // what the queue did afterwards.
            services.RemoveAll<IDeferredWork>();
            services.AddSingleton<IDeferredWork>(Deferred);

            services.RemoveAll<IPlatformTelegramBotSender>();
            services.AddSingleton<IPlatformTelegramBotSender>(Telegram);

            // #5290 — a fake at the PORT rather than swapping TelegramDbContext for InMemory like the two
            // contexts above: TelegramDbContext's EnabledCommands column (`text[]` + a List<->array
            // converter, TelegramDbContext.cs:136-141) is real-Postgres-only — the InMemory provider's own
            // element-mapping convention tries to compose a SECOND converter over it and throws building
            // the model, for every test in this file, not only the ones this task added. That is a defect
            // in TelegramDbContext's InMemory-readiness, unrelated to this door; filed as its own item
            // rather than fixed here (flowos-ops board), and this fake sidesteps it exactly the way `Sms`
            // and `Telegram` above already sidestep needing a real SMS/Telegram provider.
            services.RemoveAll<IPlatformTelegramBindingRepository>();
            services.AddSingleton<IPlatformTelegramBindingRepository>(TelegramBindings);

            // #5297 — settable per-test so the Telegram-then-SMS fallback race can be forced onto the
            // SAME instant deterministically, rather than hoping two real GetUtcNow() calls happen to
            // land within the same tick. Falls through to real time when FixedNow is unset, so every
            // other test in this file is unaffected.
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);

            // Recovery ends in SignInAsync, which protects the Identity cookie — and the default
            // key ring wants a filesystem directory this test host cannot create, so the sign-in threw
            // before the door was ever measured. Ephemeral keys keep the assertion about the door
            // rather than about the machine it runs on.
            services.AddSingleton<IDataProtectionProvider, EphemeralDataProtectionProvider>();
        });
    }
}

/// #5297 — real time by default; a test sets <see cref="FixedNow"/> to freeze it, then clears it
/// (nulls it back out) so later tests in the same class fixture see real time again.
public sealed class SwitchableTimeProvider : TimeProvider
{
    public DateTimeOffset? FixedNow { get; set; }

    public override DateTimeOffset GetUtcNow() => FixedNow ?? base.GetUtcNow();
}

/// DEC-365 — records the letters. <c>Configured</c> is false until a test says otherwise: an SMTP host is a deployment fact, and the claim door must
/// answer the old refusal when there is none.
public sealed class CapturingEmailSender : FlowOS.Modules.Notifications.Application.IEmailSender
{
    public List<FlowOS.Modules.Notifications.Application.EmailMessage> Sent { get; } = [];

    public bool Configured { get; set; }

    public bool IsConfigured => Configured;

    public Task<bool> SendAsync(FlowOS.Modules.Notifications.Application.EmailMessage message, CancellationToken cancellationToken)
    {
        Sent.Add(message);
        return Task.FromResult(true);
    }
}

/// Records what would have been texted. <c>IsConfigured</c> is true because a false there makes
/// <c>SendPhoneVerificationCodeHandler</c> throw before composing anything — which would test the
/// unconfigured-provider path, not this door.
public sealed class CapturingSmsSender : ISmsSender
{
    public List<SmsMessage> Sent { get; } = [];

    public bool IsConfigured => true;

    public Task<bool> SendAsync(SmsMessage message, CancellationToken cancellationToken)
    {
        Sent.Add(message);
        return Task.FromResult(true);
    }
}

/// Records what the platform bot would have sent, in place of the real Telegram.Bot client this door
/// would otherwise construct with an unconfigured (in tests) token.
public sealed class CapturingTelegramBotSender : IPlatformTelegramBotSender
{
    public List<(long ChatId, string Text)> Sent { get; } = [];

    /// #5297 — defaults true (the bot has a token) so existing FailSends tests keep exercising a
    /// genuine SEND failure, not the unconfigured-shortcut path. Set false to test that shortcut
    /// specifically: HandleForgotPasswordPhone must never call SendAsync at all in that case.
    public bool IsConfigured { get; set; } = true;

    /// Set true to make every send report failure without recording it as sent — the shape
    /// `PlatformTelegramBotSender` itself reports when the bot is unconfigured or the API call throws.
    public bool FailSends { get; set; }

    public Task<bool> SendAsync(long chatId, string text, CancellationToken cancellationToken)
    {
        Assert.True(IsConfigured, "HandleForgotPasswordPhone must check IsConfigured before ever calling SendAsync (#5297).");

        if (FailSends)
            return Task.FromResult(false);

        Sent.Add((chatId, text));
        return Task.FromResult(true);
    }

    public Task<bool> SendRequestContactAsync(long chatId, string text, CancellationToken cancellationToken)
    {
        if (FailSends)
            return Task.FromResult(false);

        Sent.Add((chatId, text));
        return Task.FromResult(true);
    }
}

/// In-memory double at the PORT — see the comment where this is registered for why TelegramDbContext
/// itself cannot be swapped for InMemory here. Only the two methods this door calls are exercised;
/// the rest throw rather than silently answering "nothing", so a test that starts relying on them fails
/// loudly instead of passing against an empty stub.
public sealed class FakePlatformTelegramBindingRepository : IPlatformTelegramBindingRepository
{
    public List<PlatformTelegramBinding> Bindings { get; } = [];

    public Task AddAsync(PlatformTelegramBinding binding, CancellationToken cancellationToken)
    {
        Bindings.Add(binding);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<PlatformTelegramBinding>> ListActiveByActorAsync(
        PlatformActorId actorId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PlatformTelegramBinding>>(
            Bindings.Where(b => b.ActorId == actorId && b.IsActive).ToList());

    public Task<bool> HasActiveBindingAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
        Task.FromResult(Bindings.Any(b => b.ActorId == actorId && b.IsActive));

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<PlatformTelegramBinding?> FindByCodeAsync(string code, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not exercised by this door; add a real implementation if a test needs it.");

    // DEC-432 — the claims factory asks it for a Telegram-keyed account signing in.
    public Task<PlatformTelegramBinding?> FindActiveByTelegramUserIdAsync(long telegramUserId, CancellationToken cancellationToken) =>
        Task.FromResult(Bindings.FirstOrDefault(b => b.TelegramUserId == telegramUserId && b.IsActive));
}

/// #5249 — holds what a door deferred instead of running it. The real queue runs each item in its own
/// scope; this one hands the caller's scope to every item for the same reason: the request's scope is
/// exactly what a deferred item must not depend on.
public sealed class RecordingDeferredWork : IDeferredWork
{
    private readonly List<Func<IServiceProvider, CancellationToken, Task>> _pending = [];

    public int PendingCount => _pending.Count;

    public void Clear() => _pending.Clear();

    public void Enqueue(string name, Func<IServiceProvider, CancellationToken, Task> work) => _pending.Add(work);

    public async Task RunAllAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var pending = _pending.ToList();
        _pending.Clear();

        foreach (var work in pending)
            await work(services, cancellationToken);
    }
}
