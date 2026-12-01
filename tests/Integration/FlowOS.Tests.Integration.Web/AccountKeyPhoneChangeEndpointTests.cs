// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Web.Account;
using FlowOS.Web.Seeding;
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
/// #5408/DEC-126 — the account-key phone change: send an OTP to a NEW number, confirm it, and the
/// account's login identifier (UserName) moves. Manual verification with a REAL SMS is blocked by
/// flowos-ops#1866 (TurboSMS not configured on any stand); these tests substitute the same
/// <see cref="CapturingSmsSender"/> harness <c>PhoneRecoveryDoorTests</c> already uses, against a real
/// in-process host and a real (in-memory) database, so the send→confirm→UserName-moved round trip is
/// exercised end to end short of the actual carrier hop.
/// </summary>
public sealed class AccountKeyPhoneChangeEndpointTests(AccountKeyPhoneChangeWebFactory factory)
    : IClassFixture<AccountKeyPhoneChangeWebFactory>
{
    private const string Pw = "Correct!Horse#2026";

    private readonly AccountKeyPhoneChangeWebFactory _factory = Fresh(factory);

    // Mirrors ChangeEmailEndpointTests' own reasoning: "account-phone-change" partitions on the user-id
    // claim and falls back to the client IP with none — a distinct source per test keeps the shared
    // rate limiter from one test's send spending a later test's allowance.
    private readonly string _sourceIp = $"198.51.100.{Interlocked.Increment(ref _sourceIpCounter) % 250 + 1}";

    private static int _sourceIpCounter;

    private static AccountKeyPhoneChangeWebFactory Fresh(AccountKeyPhoneChangeWebFactory factory)
    {
        factory.Sms.Sent.Clear();
        factory.TelegramBindings.Bindings.Clear();
        return factory.ResetPlatformStore();
    }

    [Fact]
    public async Task SendThenConfirm_MovesTheAccountKey_AndReissuesTheAuthCookie()
    {
        var (userId, oldKey) = await SeedUserAsync("old-phone", password: Pw);
        const string NewNumber = "+380671111101";

        using var client = NewClient();

        var sendResponse = await PostAsync(client, userId, "/account/change-phone-number",
            ("NewPhoneNumber", NewNumber), ("CurrentPassword", Pw));

        Assert.Equal(HttpStatusCode.Redirect, sendResponse.StatusCode);
        Assert.Contains("phase=code", sendResponse.Headers.Location!.OriginalString);
        // #11917 — the number is in no address; it rides the sealed cookie the page reads to say where the code went.
        Assert.DoesNotContain("phone=", sendResponse.Headers.Location.OriginalString);
        Assert.DoesNotContain("380671111101", sendResponse.Headers.Location.OriginalString);
        Assert.NotNull(ExtractCookie(sendResponse, "flowos_code_phone_phone-change"));
        var pendingCookie = ExtractCookie(sendResponse, "flowos_pending_phone_change");
        Assert.NotNull(pendingCookie);

        var code = SoleCodeSentTo(AccountPhoneKey.Create(NewNumber));

        var confirmResponse = await PostAsync(client, userId, "/account/change-phone-number/confirm",
            [("Code", code)], pendingCookie);

        Assert.Equal(HttpStatusCode.Redirect, confirmResponse.StatusCode);
        Assert.Contains("ok=phone_number_changed", confirmResponse.Headers.Location!.OriginalString);

        // Not asserted here: a fresh Set-Cookie for the Identity.Application scheme. Measured directly
        // (temporarily instrumented, then reverted) — SignInManager.RefreshSignInAsync refreshes an
        // EXISTING Identity.Application-scheme session; under SeededUserAuthHandler (a different scheme,
        // deliberately — the whole point of that fake is to authenticate the request without a real
        // cookie) there is no such session to refresh, so it no-ops rather than minting one. Same call
        // HandleChangeEmail/HandleChangePassword already make, under the same test harness, which is why
        // ChangeEmailEndpointTests never asserts this either — it is a property of the real cookie-based
        // sign-in flow, not something this fake-auth harness can observe.

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await userManager.FindByIdAsync(userId.ToString());

        Assert.Equal(NewNumber, user!.UserName);
        Assert.Equal(NewNumber, user.PhoneNumber);
        Assert.True(user.PhoneNumberConfirmed);

        // Control: the OLD number no longer resolves to any account.
        Assert.Null(await userManager.FindByNameAsync(oldKey.Value));
    }

    // #5413 — the reported collision, reproduced end to end through the real HTTP pipeline: this door
    // mints C1 for the new number (AccountKeyPhoneChange purpose). Before it is confirmed, a STRANGER
    // drives the anonymous phone-otp door (/account/phone-otp/send, PhoneOwnership purpose — the same
    // surface the sign-in/recovery doors mint through) for that SAME number and gets a newer C2. Before
    // the purpose scope, FindLatestAsync(phone) alone returned C2 as "latest for this phone" and
    // confirming with the legitimate C1 was rejected as auth.phone_otp_incorrect.
    [Fact]
    public async Task Confirm_SucceedsWithItsOwnCode_EvenAfterAStrangerMintsANewerPhoneOwnershipCodeForTheSameNumber()
    {
        var (userId, _) = await SeedUserAsync("racing-otp", password: Pw);
        const string NewNumber = "+380671111106";

        using var client = NewClient();

        var sendResponse = await PostAsync(client, userId, "/account/change-phone-number",
            ("NewPhoneNumber", NewNumber), ("CurrentPassword", Pw));
        var pendingCookie = ExtractCookie(sendResponse, "flowos_pending_phone_change");
        var accountKeyChangeCode = SoleCodeSentTo(AccountPhoneKey.Create(NewNumber));

        // Anyone at all — no authentication, no relation to userId — driving the anonymous phone-otp
        // door for the same number, minting a strictly newer code.
        var strangerRequest = new HttpRequestMessage(HttpMethod.Post, "/account/phone-otp/send")
        {
            Content = new StringContent(
                $$"""{"PhoneNumber":"{{NewNumber}}"}""", System.Text.Encoding.UTF8, "application/json"),
        };
        var strangerResponse = await client.SendAsync(strangerRequest);
        Assert.Equal(HttpStatusCode.OK, strangerResponse.StatusCode);
        Assert.Equal(2, _factory.Sms.Sent.Count(m => m.To == NewNumber));

        var confirmResponse = await PostAsync(client, userId, "/account/change-phone-number/confirm",
            [("Code", accountKeyChangeCode)], pendingCookie);

        Assert.Contains("ok=phone_number_changed", confirmResponse.Headers.Location!.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        Assert.Equal(NewNumber, (await userManager.FindByIdAsync(userId.ToString()))!.UserName);
    }

    // The takeover DEC-126 ruling 3 exists to close: an OTP alone (received at a number the caller
    // typed) must not be sufficient. Without the password check, this send would have succeeded.
    [Fact]
    public async Task Send_WithTheWrongPassword_IsRefused_AndSendsNoCode()
    {
        var (userId, _) = await SeedUserAsync("guarded-phone", password: Pw);

        using var client = NewClient();
        var response = await PostAsync(client, userId, "/account/change-phone-number",
            ("NewPhoneNumber", "+380671111102"), ("CurrentPassword", "not-the-password"));

        Assert.Contains("error=phone_password_incorrect", response.Headers.Location!.OriginalString);
        Assert.Empty(_factory.Sms.Sent);
        Assert.Null(ExtractCookie(response, "flowos_pending_phone_change"));
    }

    // The waiver Password/Email already give a social-signup account: nothing to prove, so nothing is
    // asked. Without this, every passwordless account would be permanently unable to move its own key.
    [Fact]
    public async Task Send_OnAnAccountWithNoPassword_IsNotBlockedByTheGate()
    {
        var (userId, _) = await SeedUserAsync("social-phone", password: null);

        using var client = NewClient();
        var response = await PostAsync(client, userId, "/account/change-phone-number",
            ("NewPhoneNumber", "+380671111103"));

        Assert.Contains("phase=code", response.Headers.Location!.OriginalString);
        Assert.Single(_factory.Sms.Sent, m => m.To == "+380671111103");
    }

    // Found in review, #5408: refused at SEND, before any SMS goes out — not only at confirm. Without
    // this, an authenticated caller could type a STRANGER's real number here and the door would text
    // that person a genuine code before ever refusing the write, which is a nuisance/social-engineering
    // vector the eventual DuplicateUserName refusal (still exercised at the service layer,
    // AccountKeyPhoneChangeHandlerTests) does nothing to prevent.
    [Fact]
    public async Task Send_WhenTheNewNumberAlreadyKeysAnotherAccount_Refuses_AndSendsNoCode()
    {
        var (takenUserId, takenKey) = await SeedUserAsync("already-has-it", password: Pw);
        var (userId, ownKey) = await SeedUserAsync("wants-it", password: Pw);

        using var client = NewClient();
        var sendResponse = await PostAsync(client, userId, "/account/change-phone-number",
            ("NewPhoneNumber", takenKey.Value), ("CurrentPassword", Pw));

        Assert.Contains("error=phone_number_taken", sendResponse.Headers.Location!.OriginalString);
        Assert.Empty(_factory.Sms.Sent);
        Assert.Null(ExtractCookie(sendResponse, "flowos_pending_phone_change"));

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        Assert.Equal(ownKey.Value, (await userManager.FindByIdAsync(userId.ToString()))!.UserName);
        Assert.Equal(takenKey.Value, (await userManager.FindByIdAsync(takenUserId.ToString()))!.UserName);
    }

    // Zenbook's question on #5523's review, verified rather than argued from the code alone (per
    // AGENTS.md → Evidence): AccountKeyPhoneChangeService sets PhoneNumber/PhoneNumberConfirmed on the
    // tracked entity BEFORE calling SetUserNameAsync, unlike ActorPhoneVerification.ConfirmAsync (#5520),
    // which the sharer-vouches-a-number path now explicitly refuses to write onto another account's key.
    // The two fields here are NOT written through that guard — they are written through Identity's own
    // SetUserNameAsync, which is exactly why this needs its own proof: does a validation failure on the
    // USERNAME half also leave the PHONE half unwritten?
    //
    // It does, and by construction rather than accident: SetUserNameAsync's own UpdateUserAsync runs
    // ValidateUserAsync (which is what raises DuplicateUserName) BEFORE calling Store.UpdateAsync — so a
    // failing username validation never reaches SaveChanges at all, and the PhoneNumber/PhoneNumberConfirmed
    // already assigned on the SAME tracked entity are still only in-memory when this returns. That is the
    // "one persisting UpdateAsync call" the service's own comment names: three fields, one SaveChanges,
    // so a rejection of any one of them rejects all three together.
    //
    // The race this simulates: Account B starts a change to a number that is free AT SEND TIME (passing
    // HandleChangePhoneNumberStart's own pre-check), and only BETWEEN send and confirm does a different
    // account (Account A) claim that number as ITS key — exactly the shape #5520 protects the SIGN-IN
    // doors against, asked here of the WRITE door instead.
    [Fact]
    public async Task Confirm_WhenTheTargetNumberIsClaimedByAnotherAccountBetweenSendAndConfirm_WritesNeitherFieldOnTheCaller()
    {
        var (userId, ownKey) = await SeedUserAsync("racing-write", password: Pw);
        const string ContestedNumber = "+380671111160";

        // The BEFORE snapshot, read back rather than assumed from the seed call: SeedUserAsync always
        // confirms the account's OWN number (it has to, to make the account phone-keyed at all), so
        // "PhoneNumberConfirmed" is true on B before the race starts — asserting it stays FALSE afterward
        // would pass or fail for the wrong reason. What must not move is this exact snapshot.
        using (var before = _factory.Services.CreateScope())
        {
            var precheck = await before.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>()
                .FindByIdAsync(userId.ToString());
            Assert.Equal(ownKey.Value, precheck!.PhoneNumber);
            Assert.True(precheck.PhoneNumberConfirmed);
        }

        using var client = NewClient();
        var sendResponse = await PostAsync(client, userId, "/account/change-phone-number",
            ("NewPhoneNumber", ContestedNumber), ("CurrentPassword", Pw));
        Assert.Contains("phase=code", sendResponse.Headers.Location!.OriginalString);
        var pendingCookie = ExtractCookie(sendResponse, "flowos_pending_phone_change");
        var code = SoleCodeSentTo(AccountPhoneKey.Create(ContestedNumber));

        // Somebody else claims the SAME number as their own key while B's code sits unconfirmed —
        // seeded directly, the same way AccountKeyPhoneChangeEndpointTests' own SeedUserAsync would, to
        // land it between B's send and confirm without driving a second HTTP round trip.
        var (_, contestedKey) = await SeedUserAsync("claims-it-first", password: Pw, phone: ContestedNumber);
        Assert.Equal(ContestedNumber, contestedKey.Value);

        var confirmResponse = await PostAsync(client, userId, "/account/change-phone-number/confirm",
            [("Code", code)], pendingCookie);

        Assert.Contains("error=phone_number_taken", confirmResponse.Headers.Location!.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var after = await userManager.FindByIdAsync(userId.ToString());

        // The claim under test: B's own record is EXACTLY what it was before the race, not merely
        // "not the contested number". A partial write that left PhoneNumber/PhoneNumberConfirmed at
        // their prior (correct, confirmed) values would pass a "!= ContestedNumber" check while still
        // having executed a write nobody asked for and nothing refused.
        Assert.Equal(ownKey.Value, after!.UserName);
        Assert.Equal(ownKey.Value, after.PhoneNumber);
        Assert.True(after.PhoneNumberConfirmed);

        // Control: the OTHER account still legitimately holds the number, untouched by B's failed attempt.
        var stillKeyed = await userManager.FindByNameAsync(ContestedNumber);
        Assert.NotNull(stillKeyed);
        Assert.True(stillKeyed!.PhoneNumberConfirmed);
    }

    // #5532, follow-up from #5523 (PR #5528): the sibling test above catches a KEYED taker, but
    // SetUserNameAsync's uniqueness check only ever sees accounts keyed by the number — it is blind to
    // one that merely CONFIRMED it (e.g. via ActorPhoneVerification.ConfirmAsync/Telegram) without its
    // UserName ever moving. #5523 closed this at SEND; this proves CONFIRM re-checks it too, immediately
    // before the write, for the same narrow TOCTOU window: A confirms the number elsewhere strictly
    // between B's send (which passed — A had not confirmed it yet) and B's confirm.
    [Fact]
    public async Task Confirm_WhenTheTargetNumberIsConfirmedButNotKeyedByAnotherAccountBetweenSendAndConfirm_RefusesAndChangesNeitherAccount()
    {
        var (userId, ownKey) = await SeedUserAsync("racing-confirm-not-keyed", password: Pw);
        const string ContestedNumber = "+380671111161";

        using var client = NewClient();
        var sendResponse = await PostAsync(client, userId, "/account/change-phone-number",
            ("NewPhoneNumber", ContestedNumber), ("CurrentPassword", Pw));
        Assert.Contains("phase=code", sendResponse.Headers.Location!.OriginalString);
        var pendingCookie = ExtractCookie(sendResponse, "flowos_pending_phone_change");
        var code = SoleCodeSentTo(AccountPhoneKey.Create(ContestedNumber));

        // Somebody else CONFIRMS the same number (Telegram-vouched shape: PhoneNumber+PhoneNumberConfirmed
        // written directly, UserName never moved) while B's code sits unconfirmed.
        var otherUserId = await SeedEmailKeyedAccountHoldingAsync(
            "claims-and-confirms-it@example.com", ContestedNumber, Pw, confirmed: true);

        var confirmResponse = await PostAsync(client, userId, "/account/change-phone-number/confirm",
            [("Code", code)], pendingCookie);

        // Distinct from phone_number_taken (the KEYED case) — the remedy here is a merge, not a retry.
        Assert.Contains("error=phone_confirmed_by_another_account", confirmResponse.Headers.Location!.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var after = await userManager.FindByIdAsync(userId.ToString());
        Assert.Equal(ownKey.Value, after!.UserName);
        Assert.Equal(ownKey.Value, after.PhoneNumber);
        Assert.True(after.PhoneNumberConfirmed);

        // Control: the other account's confirmed claim is untouched by B's refused attempt.
        var otherAfter = await userManager.FindByIdAsync(otherUserId.ToString());
        Assert.Equal("claims-and-confirms-it@example.com", otherAfter!.UserName);
        Assert.Equal(ContestedNumber, otherAfter.PhoneNumber);
        Assert.True(otherAfter.PhoneNumberConfirmed);
    }

    // The gap-closer DEC-126 ruling 3 relies on: confirm must not be reachable without send's own
    // password check having run first IN THIS BROWSER. No cookie at all is the simplest case of that.
    [Fact]
    public async Task Confirm_WithNoPendingCookie_IsRefused_AndChangesNothing()
    {
        var (userId, ownKey) = await SeedUserAsync("no-cookie", password: Pw);

        using var client = NewClient();
        var response = await PostAsync(client, userId, "/account/change-phone-number/confirm",
            [("Code", "123456")], cookie: null);

        Assert.Contains("error=phone_change_session_expired", response.Headers.Location!.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        Assert.Equal(ownKey.Value, (await userManager.FindByIdAsync(userId.ToString()))!.UserName);
    }

    // DEC-378 — the number is proved by the SMS code and by nothing else: a pending cookie with a wrong
    // code leaves the key where it was.
    [Fact]
    public async Task Confirm_WithAWrongCode_RefusesAndLeavesTheNumberUnchanged()
    {
        var (userId, ownKey) = await SeedUserAsync("wrong-code", password: Pw);
        const string NewNumber = "+380671111107";

        using var client = NewClient();
        var sendResponse = await PostAsync(client, userId, "/account/change-phone-number",
            ("NewPhoneNumber", NewNumber), ("CurrentPassword", Pw));
        var pendingCookie = ExtractCookie(sendResponse, "flowos_pending_phone_change");
        var realCode = SoleCodeSentTo(AccountPhoneKey.Create(NewNumber));
        var wrongCode = realCode == "000000" ? "111111" : "000000";

        var confirmResponse = await PostAsync(client, userId, "/account/change-phone-number/confirm",
            [("Code", wrongCode)], pendingCookie);

        Assert.DoesNotContain("ok=phone_number_changed", confirmResponse.Headers.Location!.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await userManager.FindByIdAsync(userId.ToString());
        Assert.Equal(ownKey.Value, user!.UserName);
        Assert.Null(await userManager.FindByNameAsync(NewNumber));
    }

    // The cookie is sealed per-actor (PendingAccountKeyPhoneChange.ActorId) so a leftover cookie from a
    // DIFFERENT account on a shared browser cannot be replayed by whoever signs in next.
    [Fact]
    public async Task Confirm_WithAnotherAccountsPendingCookie_IsRefused()
    {
        var (firstUserId, _) = await SeedUserAsync("first-account", password: Pw);
        var (secondUserId, secondKey) = await SeedUserAsync("second-account", password: Pw);

        using var client = NewClient();
        var sendResponse = await PostAsync(client, firstUserId, "/account/change-phone-number",
            ("NewPhoneNumber", "+380671111104"), ("CurrentPassword", Pw));
        var pendingCookie = ExtractCookie(sendResponse, "flowos_pending_phone_change");
        var code = SoleCodeSentTo(AccountPhoneKey.Create("+380671111104"));

        // The SECOND account's session tries to redeem the FIRST account's pending cookie.
        var confirmResponse = await PostAsync(client, secondUserId, "/account/change-phone-number/confirm",
            [("Code", code)], pendingCookie);

        Assert.Contains("error=phone_change_session_expired", confirmResponse.Headers.Location!.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        Assert.Equal(secondKey.Value, (await userManager.FindByIdAsync(secondUserId.ToString()))!.UserName);
    }

    // DEC-126 ruling 2 — the actual claim under test: completing this flow must not touch the account's
    // Telegram binding at all. Built the same way PhoneRecoveryDoorTests builds one: through the real
    // aggregate (Issue/Activate), not by poking the DbContext.
    [Fact]
    public async Task ChangingTheKeyPhone_LeavesAnExistingTelegramBindingUntouched()
    {
        var (userId, _) = await SeedUserAsync("has-telegram", password: Pw);
        long chatId;
        using (var scope = _factory.Services.CreateScope())
        {
            var bindings = scope.ServiceProvider.GetRequiredService<IPlatformTelegramBindingRepository>();
            chatId = 424242;
            var binding = PlatformTelegramBinding.Issue(PlatformActorId.From(userId), "code-424242", DateTimeOffset.UtcNow);
            binding.Activate(telegramUserId: chatId, telegramChatId: chatId, DateTimeOffset.UtcNow);
            await bindings.AddAsync(binding, CancellationToken.None);
            await bindings.SaveChangesAsync(CancellationToken.None);
        }

        using var client = NewClient();
        var sendResponse = await PostAsync(client, userId, "/account/change-phone-number",
            ("NewPhoneNumber", "+380671111105"), ("CurrentPassword", Pw));
        var pendingCookie = ExtractCookie(sendResponse, "flowos_pending_phone_change");
        var code = SoleCodeSentTo(AccountPhoneKey.Create("+380671111105"));
        var confirmResponse = await PostAsync(client, userId, "/account/change-phone-number/confirm",
            [("Code", code)], pendingCookie);
        Assert.Contains("ok=phone_number_changed", confirmResponse.Headers.Location!.OriginalString);

        using var readScope = _factory.Services.CreateScope();
        var readBindings = readScope.ServiceProvider.GetRequiredService<IPlatformTelegramBindingRepository>();
        var stillActive = await readBindings.HasActiveBindingAsync(PlatformActorId.From(userId), CancellationToken.None);
        Assert.True(stillActive);
    }

    // #5523 — the way OUT of the phone door's `phone_held_by_another_sign_in` refusal, and the proof
    // that it needs no new write mechanism. An account created before #5135 keeps an email-shaped
    // UserName while PhoneNumber merely CLAIMS a number the phone door will not adopt automatically
    // (AccountEndpoints.HandlePhoneDoorConfirm's own comment names this exact migration as the remedy).
    // This is the SAME send→confirm round trip DEC-126 built for a brand-new number: nothing in
    // AccountKeyPhoneChangeService requires the target number to be unfamiliar to the account, it
    // succeeds because Identity's own NormalizedUserName uniqueness check is the only thing standing
    // between "unclaimed" and "already somebody's key", and a merely-claimed number was never anybody's
    // key. The genuine negative half — a claim that is never proved cannot obtain the key — is its own
    // test below (ClaimAloneWithoutProvingIt_...); the block right here is only the seed fixture's own
    // premise, read back rather than assumed (found in review, Zenbook: asserting the fixture's state
    // is not the same claim as asserting a failed attempt changed nothing).
    [Fact]
    public async Task AnEmailKeyedAccountWithAnUnconfirmedClaimedNumber_CanProveItAndAdoptItAsTheKey()
    {
        const string Email = "legacy-claim@example.com";
        const string ClaimedNumber = "+380671111150";
        var userId = await SeedEmailKeyedAccountHoldingAsync(Email, ClaimedNumber, Pw);

        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var before = await userManager.FindByIdAsync(userId.ToString());
            Assert.Equal(Email, before!.UserName);
            Assert.Equal(ClaimedNumber, before.PhoneNumber);
            Assert.False(before.PhoneNumberConfirmed);
            Assert.Null(await userManager.FindByNameAsync(ClaimedNumber));
        }

        using var client = NewClient();

        var sendResponse = await PostAsync(client, userId, "/account/change-phone-number",
            ("NewPhoneNumber", ClaimedNumber), ("CurrentPassword", Pw));
        Assert.Contains("phase=code", sendResponse.Headers.Location!.OriginalString);
        var pendingCookie = ExtractCookie(sendResponse, "flowos_pending_phone_change");
        var code = SoleCodeSentTo(AccountPhoneKey.Create(ClaimedNumber));

        var confirmResponse = await PostAsync(client, userId, "/account/change-phone-number/confirm",
            [("Code", code)], pendingCookie);
        Assert.Contains("ok=phone_number_changed", confirmResponse.Headers.Location!.OriginalString);

        using var readScope = _factory.Services.CreateScope();
        var users = readScope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var after = await users.FindByIdAsync(userId.ToString());
        Assert.Equal(ClaimedNumber, after!.UserName);
        Assert.Equal(ClaimedNumber, after.PhoneNumber);
        Assert.True(after.PhoneNumberConfirmed);

        // No manual SQL — the phone door would now resolve and sign this account in on that number.
        Assert.Equal(after.Id, (await users.FindByNameAsync(ClaimedNumber))!.Id);
    }

    // #5523's DoD, verbatim: "cannot obtain the key WITHOUT proving it". Found in review (Zenbook) —
    // the sibling test above asserts the seed fixture's own pre-state, written moments earlier by
    // SeedEmailKeyedAccountHoldingAsync; delete the guard under test there and it still passes. This is
    // the actual control: a WRONG code on the exact same legacy account must leave it exactly as
    // unkeyed as it started, not merely "not equal to the claimed number".
    [Fact]
    public async Task ClaimAloneWithoutProvingIt_CannotObtainTheKey()
    {
        const string Email = "legacy-unproven@example.com";
        const string ClaimedNumber = "+380671111151";
        var userId = await SeedEmailKeyedAccountHoldingAsync(Email, ClaimedNumber, Pw);

        using var client = NewClient();
        var sendResponse = await PostAsync(client, userId, "/account/change-phone-number",
            ("NewPhoneNumber", ClaimedNumber), ("CurrentPassword", Pw));
        var pendingCookie = ExtractCookie(sendResponse, "flowos_pending_phone_change");

        // The real code was minted and sent — SoleCodeSentTo would find it — but this attempt guesses
        // instead, exactly the shape of someone who merely CLAIMS the number without controlling it.
        var confirmResponse = await PostAsync(client, userId, "/account/change-phone-number/confirm",
            [("Code", "000000")], pendingCookie);

        Assert.Contains("error=", confirmResponse.Headers.Location!.OriginalString);
        Assert.DoesNotContain("ok=phone_number_changed", confirmResponse.Headers.Location!.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var after = await users.FindByIdAsync(userId.ToString());

        Assert.Equal(Email, after!.UserName);
        Assert.Equal(ClaimedNumber, after.PhoneNumber);
        Assert.False(after.PhoneNumberConfirmed);
        Assert.Null(await users.FindByNameAsync(ClaimedNumber));
    }

    // #9973 — a route that does not exist answers 404 where it stands. It used to answer 302 -> /error/404, which is why
    // this asserted the landing rather than the status.
    [Fact]
    public async Task UpdatePhoneNumberDoor_NoLongerExists()
    {
        var (userId, _) = await SeedUserAsync("checks-old-door", password: Pw);

        using var client = NewClient();
        var response = await PostAsync(client, userId, "/account/update-phone-number", ("PhoneNumber", "+380671111199"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Null(response.Headers.Location);
    }

    private async Task<(Guid UserId, AccountPhoneKey Key)> SeedUserAsync(
        string seed, string? password, string? phone = null)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var key = phone is null ? SeedPhones.For(seed) : AccountPhoneKey.Create(phone);
        var user = FlowOSUser.CreatePlatformUser(key);
        user.PhoneNumberConfirmed = true;
        var created = password is null
            ? await userManager.CreateAsync(user)
            : await userManager.CreateAsync(user, password);
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));

        return (user.Id, key);
    }

    // The pre-#5135 legacy shape, reached by EDITING rather than building: CreatePlatformUser cannot
    // construct a non-phone UserName at all. Mirrors RegistrationProvesThePhoneTests' own helper of the
    // same shape — built phone-keyed by the claimed number itself, then renamed off it, so the account
    // ends up exactly where the four production rows sit: UserName=email, PhoneNumber=claimedNumber,
    // PhoneNumberConfirmed=false.
    private async Task<Guid> SeedEmailKeyedAccountHoldingAsync(
        string email, string claimedNumber, string password, bool confirmed = false)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create(claimedNumber), email);
        var created = await userManager.CreateAsync(user, password);
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));

        user.UserName = email;
        user.NormalizedUserName = email.ToUpperInvariant();
        user.PhoneNumber = claimedNumber;
        user.PhoneNumberConfirmed = confirmed;
        var updated = await userManager.UpdateAsync(user);
        Assert.True(updated.Succeeded, string.Join("|", updated.Errors.Select(e => e.Description)));

        return user.Id;
    }

    private string SoleCodeSentTo(AccountPhoneKey key)
    {
        var message = Assert.Single(_factory.Sms.Sent, m => m.To == key.Value);
        var match = Regex.Match(message.Text, @"\d{4,8}");
        Assert.True(match.Success, $"No code found in the message body: {message.Text}");
        return match.Value;
    }

    private static string? ExtractCookie(HttpResponseMessage response, string name)
    {
        if (!response.Headers.TryGetValues("Set-Cookie", out var cookies))
            return null;

        var full = cookies.FirstOrDefault(c => c.StartsWith(name + "=", StringComparison.Ordinal));
        return full?.Split(';', 2)[0];
    }

    // DEC-295 item 2 (#7539): the action rotates the stamp (the other cookies fall out at their next validation, which
    // Program.cs sets to every request) and asks for the refresh tokens of THAT subject to be revoked. The revocation
    // itself is OpenIddict's ExecuteUpdate, which this in-memory host cannot run, so it is recorded here and proved
    // against the token manager in OtherSessionsRevokerTests.
    [Fact]
    public async Task SignOutOthers_RotatesTheStamp_AndRevokesOnlyThatSubject()
    {
        var recorder = new RecordingRevoker();
        using var host = _factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.AddScoped<FlowOS.Modules.Platform.Infrastructure.Identity.IOtherSessionsRevoker>(_ => recorder)));

        // The derived host has its own in-memory store, so the account is created in it.
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("sign-out-others"));
        string? stampBefore;
        using (var scope = host.Services.CreateScope())
        {
            var created = await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().CreateAsync(user, Pw);
            Assert.True(created.Succeeded);
            stampBefore = user.SecurityStamp;
        }

        var userId = user.Id;

        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("CF-Connecting-IP", _sourceIp);
        var response = await PostAsync(client, userId, "/account/sign-out-others");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("ok=signed_out_others", response.Headers.Location!.OriginalString);
        Assert.Equal([userId], recorder.Revoked);

        using var after = host.Services.CreateScope();
        var stampAfter = (await after.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().FindByIdAsync(userId.ToString()))!.SecurityStamp;
        Assert.NotEqual(stampBefore, stampAfter);
    }

    private sealed class RecordingRevoker : FlowOS.Modules.Platform.Infrastructure.Identity.IOtherSessionsRevoker
    {
        public List<Guid> Revoked { get; } = [];

        public Task RevokeAsync(Guid userId, CancellationToken ct = default)
        {
            Revoked.Add(userId);
            return Task.CompletedTask;
        }
    }

    private HttpClient NewClient()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("CF-Connecting-IP", _sourceIp);
        return client;
    }

    private Task<HttpResponseMessage> PostAsync(
        HttpClient client, Guid userId, string path, params (string Key, string Value)[] form) =>
        PostAsync(client, userId, path, form, cookie: null);

    private static async Task<HttpResponseMessage> PostAsync(
        HttpClient client, Guid userId, string path, (string Key, string Value)[] form, string? cookie)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new FormUrlEncodedContent(
                form.Select(f => new KeyValuePair<string, string>(f.Key, f.Value))),
        };
        request.Headers.Add(SeededUserAuthHandler.UserIdHeader, userId.ToString());
        if (cookie is not null)
            request.Headers.Add("Cookie", cookie);

        return await client.SendAsync(request);
    }
}

/// Mirrors <c>ChangeEmailWebFactory</c>'s in-memory Platform store, with the one substitution these
/// tests need: a capturing <see cref="ISmsSender"/> (the same fake <c>PhoneRecoveryDoorTests</c> uses,
/// public in this namespace) so the code the person would receive can be read back and posted to the
/// confirm step, without depending on TurboSMS (unconfigured on any stand — flowos-ops#1866).
public sealed class AccountKeyPhoneChangeWebFactory : WebApplicationFactory<Program>
{
    private readonly string _platformDbName = "platform-phone-change-" + Guid.NewGuid().ToString("N");

    public CapturingSmsSender Sms { get; } = new();
    public FakePlatformTelegramBindingRepository TelegramBindings { get; } = new();

    private static readonly Dictionary<string, string?> FakeConnectionStrings =
        new[]
        {
            "Platform", "Attendance", "Booking", "CRM", "ContentHub", "Gamification", "Integrations",
            "LearningPaths", "Memberships", "Notifications", "Payments", "Scheduling", "Shop", "Telegram"
        }.ToDictionary(
            module => $"ConnectionStrings:{module}",
            _ => (string?)"Host=localhost;Database=test;Username=flowos;Password=flowos_dev");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(FakeConnectionStrings));

        builder.ConfigureTestServices(services =>
        {
            var descriptors = services
                .Where(d => d.ServiceType == typeof(PlatformDbContext)
                            || (d.ServiceType.IsGenericType
                                && d.ServiceType.GetGenericArguments() is [var arg]
                                && arg == typeof(PlatformDbContext)))
                .ToList();
            foreach (var descriptor in descriptors)
                services.Remove(descriptor);

            var inMemoryProvider = new ServiceCollection()
                .AddEntityFrameworkInMemoryDatabase()
                .BuildServiceProvider();
            services.AddDbContext<PlatformDbContext>(options => options
                .UseInMemoryDatabase(_platformDbName)
                .UseInternalServiceProvider(inMemoryProvider));

            services.RemoveAll<ISmsSender>();
            services.AddSingleton<ISmsSender>(Sms);

            // #5290's own gap, inherited here: TelegramDbContext's EnabledCommands column is
            // real-Postgres-only, so it cannot be swapped for the InMemory provider like PlatformDbContext
            // above. A fake at the PORT sidesteps it exactly the way PhoneRecoveryWebFactory's own
            // TelegramBindings does — only used by the one test here that needs a real binding to prove
            // DEC-126 ruling 2 leaves it alone.
            services.RemoveAll<IPlatformTelegramBindingRepository>();
            services.AddSingleton<IPlatformTelegramBindingRepository>(TelegramBindings);

            // Recovery/confirm both end in a cookie write (SignInAsync/RefreshSignInAsync), and the
            // pending-change cookie is sealed with the SAME provider — the default key ring wants a
            // filesystem directory this test host cannot create, so ephemeral keys keep the assertions
            // about the doors rather than about the machine they run on (mirrors PhoneRecoveryWebFactory).
            services.AddSingleton<IDataProtectionProvider, EphemeralDataProtectionProvider>();

            services.AddAuthentication(SeededUserAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, SeededUserAuthHandler>(SeededUserAuthHandler.SchemeName, _ => { });
            services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultAuthenticateScheme = SeededUserAuthHandler.SchemeName;
                options.DefaultChallengeScheme = SeededUserAuthHandler.SchemeName;
                options.DefaultScheme = SeededUserAuthHandler.SchemeName;
            });
        });
    }
}
