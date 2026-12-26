// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using FlowOS.Web.Telegram;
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
/// #5304 — the Telegram door, walked the way a PERSON walks it: press the key, land somewhere, press
/// Start in Telegram, end up signed in.
/// </summary>
/// <remarks>
/// The suite that existed before this one called <c>/account/telegram-signin/complete</c> directly and
/// passed, while the door could not be completed by anybody: the browser was navigated away to t.me and
/// NOTHING in the product ever produced a link back to that endpoint. A test that starts at the endpoint
/// cannot see either half of that, so every test here starts at the key the person presses and only ever
/// follows links it read off the response — never a URL it composed itself. Where a URL is constructed
/// below it is the BOT's side (the webhook payload), which is Telegram's to compose, not the product's.
/// </remarks>
public sealed class TelegramSignInDoorCompletionTests : IClassFixture<TelegramSignInDoorWebFactory>
{
    private const string Start = "/account/telegram-signin/start";
    private const string Webhook = "/telegram/platform-webhook/test-webhook";
    private const long TelegramUserId = 770_001;

    private readonly TelegramSignInDoorWebFactory _factory;

    public TelegramSignInDoorCompletionTests(TelegramSignInDoorWebFactory factory)
    {
        _factory = factory;
        _factory.Bot.Sent.Clear();
    }

    // The whole defect, in one test. It fails on the shipped code at the FIRST assertion (the door
    // redirected to t.me) and, with only that half fixed, at the third (no link to the completion).
    [Fact]
    public async Task PressingTheKey_ThenStartingTheBot_SignsThePersonIn_WithoutEverLeavingTheBrowser()
    {
        var user = await CreateBoundAccountAsync("+380671230001", TelegramUserId);

        using var client = NewClient();
        var started = await client.PostAsync(Start, Empty());

        // (a) The door does not navigate this tab away. The tab holds the session cookie that was just
        // written, and it is the only thing in the world that can spend the code.
        Assert.Equal(HttpStatusCode.Redirect, started.StatusCode);
        var waiting = started.Headers.Location!.OriginalString;
        Assert.StartsWith("/account/telegram-signin/waiting?code=", waiting, StringComparison.Ordinal);
        Assert.DoesNotContain("t.me", waiting, StringComparison.OrdinalIgnoreCase);

        var page = await (await client.GetAsync(waiting)).Content.ReadAsStringAsync();

        // (b) The person can still REACH Telegram — the deep link is on the page, opened in a new tab
        // rather than by navigating this one.
        Assert.Contains("https://t.me/flowos_test_bot?start=si_", page, StringComparison.Ordinal);
        Assert.Contains("target=\"_blank\"", page, StringComparison.Ordinal);

        // (c) …and the page carries the ONE url that finishes a sign-in. This is the assertion the whole
        // file exists for: before #5304 a grep across src/, tests/ and docs/ found no producer of it.
        var complete = SoleCompleteLink(page);

        // (d) #5326 — the digits the person sends to the bot are ON this page, and following the link
        // alone no longer finishes anything (see TheLinkAlone_SignsNobodyIn below for that half).
        var number = ConfirmationNumberOn(page);

        await PressStartInTelegramAsync(client, CodeOf(waiting), TelegramUserId);
        await SendConfirmationNumberAsync(client, number, TelegramUserId);

        var finished = await client.GetAsync(complete);

        // #6368 — an existing account's Telegram sign-in lands home, on «Актуальне».
        Assert.Equal(HttpStatusCode.Redirect, finished.StatusCode);
        Assert.Equal("/me/feed", finished.Headers.Location!.OriginalString);
        Assert.Contains(finished.Headers.GetValues("Set-Cookie"),
            cookie => cookie.StartsWith(".AspNetCore.Identity.Application", StringComparison.Ordinal));

        // The premise, so a redirect that happened to carry a cookie for someone else would not pass:
        // the bot really did answer this person, in their own chat. Two messages now — the request for
        // the number, then «Готово».
        Assert.Equal(2, _factory.Bot.Sent.Count(m => m.ChatId == TelegramUserId));
        Assert.NotNull(user);
    }

    // The automatic half. The page does not ask the person to press anything after Telegram — it polls,
    // and the poll is what turns "Готово" in the bot into a signed-in browser. Read twice on purpose:
    // one read cannot distinguish "not yet" from "never", which is the whole point of the endpoint.
    [Fact]
    public async Task TheWaitingPagesPoll_TurnsFromWaitingToReady_WhenTheBotHalfHappens()
    {
        await CreateBoundAccountAsync("+380671230002", 770_002);

        using var client = NewClient();
        var waiting = (await client.PostAsync(Start, Empty())).Headers.Location!.OriginalString;
        var code = CodeOf(waiting);
        var statusUrl = StatusUrlOn(await (await client.GetAsync(waiting)).Content.ReadAsStringAsync());

        Assert.Equal("Waiting", await ProgressAsync(client, statusUrl));

        await PressStartInTelegramAsync(client, code, 770_002);

        // #5326 — still Waiting. Following the link is not the bot half any more; matching the number
        // is. This line is the poll's view of the defect the whole change is about.
        Assert.Equal("Waiting", await ProgressAsync(client, statusUrl));

        await SendConfirmationNumberAsync(
            client, ConfirmationNumberOn(await (await client.GetAsync(waiting)).Content.ReadAsStringAsync()), 770_002);

        Assert.Equal("Ready", await ProgressAsync(client, statusUrl));
    }

    // The anti-oracle, and the reason the poll may be anonymous at all. The code travels through
    // Telegram in plain sight; a second browser holding it must learn nothing — not whether it is real,
    // not whether someone just resolved it. Its answer is the one an expired code gets.
    [Fact]
    public async Task ASecondBrowserHoldingTheCode_IsToldNothing_EvenAfterItResolves()
    {
        await CreateBoundAccountAsync("+380671230003", 770_003);

        using var minting = NewClient();
        var waiting = (await minting.PostAsync(Start, Empty())).Headers.Location!.OriginalString;
        var code = CodeOf(waiting);
        var statusUrl = StatusUrlOn(await (await minting.GetAsync(waiting)).Content.ReadAsStringAsync());

        var page = await (await minting.GetAsync(waiting)).Content.ReadAsStringAsync();
        await PressStartInTelegramAsync(minting, code, 770_003);
        await SendConfirmationNumberAsync(minting, ConfirmationNumberOn(page), 770_003);

        // The control: the browser that minted it CAN see the resolution, so "Dead" below is the missing
        // cookie and not a code that never resolved.
        Assert.Equal("Ready", await ProgressAsync(minting, statusUrl));

        using var onlooker = NewClient();
        Assert.Equal("Dead", await ProgressAsync(onlooker, statusUrl));

        // And an outright invented code answers identically, so the two are indistinguishable.
        Assert.Equal("Dead", await ProgressAsync(onlooker, "/account/telegram-signin/status?code=si_nobody"));
    }

    // ── #5326 ──────────────────────────────────────────────────────────────────────────────────────
    //
    // THE REGRESSION, walked the way the attack would be. Mallory presses the key in HER browser and
    // sends the link to a stranger; the stranger taps it, in good faith, in their own Telegram. On the
    // shipped code that signed MALLORY'S browser in as the stranger, in one tap, with every step
    // genuine. Here the tap buys nothing, because the two digits are on a screen the stranger has
    // never seen.
    [Fact]
    public async Task TheLinkAlone_SignsNobodyIn_WhenTheNumberOnTheScreenIsNeverSent()
    {
        await CreateBoundAccountAsync("+380671230004", 770_004);

        using var mallory = NewClient();
        var waiting = (await mallory.PostAsync(Start, Empty())).Headers.Location!.OriginalString;
        var page = await (await mallory.GetAsync(waiting)).Content.ReadAsStringAsync();
        var complete = SoleCompleteLink(page);

        // The stranger's tap. Their own Telegram account, their own chat — nothing about this update is
        // forged, which is exactly why nothing downstream can tell it from the honest case.
        await PressStartInTelegramAsync(mallory, CodeOf(waiting), 770_004);

        var finished = await mallory.GetAsync(complete);

        Assert.Equal(HttpStatusCode.Redirect, finished.StatusCode);
        Assert.Contains("error=telegram_link_expired", finished.Headers.Location!.OriginalString, StringComparison.Ordinal);

        // No session was issued. Asserted separately from the redirect because a redirect that ALSO set
        // the cookie would satisfy the line above and be the whole defect.
        Assert.DoesNotContain(
            finished.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [],
            cookie => cookie.StartsWith(".AspNetCore.Identity.Application", StringComparison.Ordinal));

        // And the control, so the refusal above is the missing number rather than a door that stopped
        // working: the same code, same browser, same stranger — plus the digits — does sign in.
        await SendConfirmationNumberAsync(mallory, ConfirmationNumberOn(page), 770_004);

        var retried = await mallory.GetAsync(complete);

        Assert.Contains(retried.Headers.GetValues("Set-Cookie"),
            cookie => cookie.StartsWith(".AspNetCore.Identity.Application", StringComparison.Ordinal));
    }

    // The number is shown to the browser that MINTED the code and to nobody else — the code travels
    // through Telegram in plain sight, so a page that rendered the digits off the `?code=` alone would
    // publish them to precisely the person this step exists to stop.
    [Fact]
    public async Task TheConfirmationNumber_IsShownOnlyToTheMintingBrowser()
    {
        await CreateBoundAccountAsync("+380671230005", 770_005);

        using var minting = NewClient();
        var waiting = (await minting.PostAsync(Start, Empty())).Headers.Location!.OriginalString;

        // The control: with the cookie, the digits are there.
        ConfirmationNumberOn(await (await minting.GetAsync(waiting)).Content.ReadAsStringAsync());

        using var onlooker = NewClient();
        var seen = await onlooker.GetAsync(waiting);

        Assert.Equal(HttpStatusCode.Redirect, seen.StatusCode);
        Assert.Contains("error=telegram_session_lost", seen.Headers.Location!.OriginalString, StringComparison.Ordinal);
    }

    // A wrong number is refused and does not spend the code — the person mistyped, and the digits are
    // still on their screen.
    [Fact]
    public async Task AWrongNumber_LeavesTheCodeUnresolved_AndTheRightOneStillWorks()
    {
        await CreateBoundAccountAsync("+380671230006", 770_006);

        using var client = NewClient();
        var waiting = (await client.PostAsync(Start, Empty())).Headers.Location!.OriginalString;
        var page = await (await client.GetAsync(waiting)).Content.ReadAsStringAsync();
        var number = ConfirmationNumberOn(page);
        var statusUrl = StatusUrlOn(page);

        await PressStartInTelegramAsync(client, CodeOf(waiting), 770_006);
        await SendConfirmationNumberAsync(client, number == "00" ? "99" : "00", 770_006);

        Assert.Equal("Waiting", await ProgressAsync(client, statusUrl));

        await SendConfirmationNumberAsync(client, number, 770_006);

        Assert.Equal("Ready", await ProgressAsync(client, statusUrl));
    }

    /// The bot's side of the flow, as Telegram delivers it — a raw webhook POST, not a handler call.
    private Task PressStartInTelegramAsync(HttpClient client, string code, long telegramUserId) =>
        SendInTelegramAsync(client, "/start " + code, telegramUserId);

    /// #5326 — the second thing the person does in the bot, and since #5326 the one that actually makes
    /// the code spendable. Sent as an ordinary message because that is what it is: two digits typed
    /// into a chat.
    private Task SendConfirmationNumberAsync(HttpClient client, string number, long telegramUserId) =>
        SendInTelegramAsync(client, number, telegramUserId);

    private async Task SendInTelegramAsync(HttpClient client, string text, long telegramUserId)
    {
        var payload = string.Concat(
            "{\"update_id\":1,\"message\":{\"message_id\":1,\"date\":1,",
            "\"from\":{\"id\":", telegramUserId, ",\"is_bot\":false,\"first_name\":\"P\"},",
            "\"chat\":{\"id\":", telegramUserId, ",\"type\":\"private\"},",
            "\"text\":\"", text, "\"}}");

        var request = new HttpRequestMessage(HttpMethod.Post, Webhook)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("X-Telegram-Bot-Api-Secret-Token", "test-secret");

        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// #5326 — the digits as the PAGE shows them, never as the test computes them. A test that read the
    /// number out of the database would pass on a page that renders nothing at all, which is the class
    /// of miss #5304 was filed about.
    private static string ConfirmationNumberOn(string html)
    {
        var match = Regex.Match(html, "class=\"tg-confirm-digits\"[^>]*>(?<n>[0-9]{2})<");
        Assert.True(match.Success, "The waiting page shows no confirmation number (#5326).");
        return match.Groups["n"].Value;
    }

    private static async Task<string> ProgressAsync(HttpClient client, string statusUrl)
    {
        var body = await (await client.GetAsync(statusUrl)).Content.ReadAsStringAsync();
        var match = Regex.Match(body, "\"progress\"\\s*:\\s*\"(?<p>[A-Za-z]+)\"");
        Assert.True(match.Success, $"No progress in the status answer: {body}");
        return match.Groups["p"].Value;
    }

    /// The completion link as it appears ON THE PAGE. Single, deliberately: two of them would mean the
    /// page offers the person a choice it has no way to explain.
    private static string SoleCompleteLink(string html)
    {
        var matches = Regex.Matches(html, "href=\"(?<url>/account/telegram-signin/complete\\?code=[^\"]+)\"");
        Assert.True(matches.Count > 0, "The waiting page carries no link to the completion endpoint (#5304).");
        var urls = matches.Select(m => m.Groups["url"].Value).Distinct().ToArray();
        return Assert.Single(urls);
    }

    private static string StatusUrlOn(string html)
    {
        var match = Regex.Match(html, "data-status-url=\"(?<url>[^\"]+)\"");
        Assert.True(match.Success, "The waiting page publishes no status url for its poll (#5304).");
        return WebUtility.HtmlDecode(match.Groups["url"].Value);
    }

    private static string CodeOf(string waitingUrl) =>
        Uri.UnescapeDataString(Regex.Match(waitingUrl, @"code=(?<c>[^&]+)").Groups["c"].Value);

    private static FormUrlEncodedContent Empty() => new([]);

    private HttpClient NewClient()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("CF-Connecting-IP", $"203.0.115.{Interlocked.Increment(ref _callerSeed) % 250 + 1}");
        return client;
    }

    private static int _callerSeed;

    /// #5397 — the case the door had no path for: an account that ALREADY EXISTS, keyed by this phone,
    /// with no Telegram authenticator yet. DEC-116/DEC-117 make the phone the identifier and Telegram one of
    /// several authenticators, so this person must be able to add the first one — but sign-in needed a
    /// binding and registration needed a free key, and an existing account has neither. On prod that
    /// closed loop locked out every pre-existing account the moment the phone door replaced the email one.
    ///
    /// Walked as a person walks it, and deliberately NOT asserted through the repository: a test that
    /// checked only for a binding row would pass on a door that creates one and still refuses to sign in.
    [Fact]
    public async Task AnExistingPhoneKeyedAccount_WithNoBindingYet_IsAdopted_AndSignedIn()
    {
        const long telegramUserId = TelegramUserId + 77;
        const string phone = "+380671230077";
        var user = await CreateUnboundAccountAsync(phone);

        using var client = NewClient();
        var started = await client.PostAsync(Start, Empty());
        var waiting = started.Headers.Location!.OriginalString;
        var page = await (await client.GetAsync(waiting)).Content.ReadAsStringAsync();
        var complete = SoleCompleteLink(page);
        var number = ConfirmationNumberOn(page);

        await PressStartInTelegramAsync(client, CodeOf(waiting), telegramUserId);
        await SendConfirmationNumberAsync(client, number, telegramUserId);

        // With no binding, the bot asks for the contact rather than signing anyone in — that request is
        // the branch under test, so assert it happened before answering it.
        Assert.Contains(_factory.Bot.Sent, m => m.ChatId == telegramUserId);
        await ShareContactAsync(client, phone, telegramUserId);

        var finished = await client.GetAsync(complete);

        Assert.Equal(HttpStatusCode.Redirect, finished.StatusCode);
        Assert.DoesNotContain("error=", finished.Headers.Location!.OriginalString, StringComparison.Ordinal);
        Assert.Contains(finished.Headers.GetValues("Set-Cookie"),
            cookie => cookie.StartsWith(".AspNetCore.Identity.Application", StringComparison.Ordinal));

        // Signed into the EXISTING account, not a second one silently created beside it — the failure
        // that would look identical from the browser.
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var found = await users.FindByNameAsync(AccountPhoneKey.Create(phone).Value);
        Assert.NotNull(found);
        Assert.Equal(user.Id, found!.Id);

        // …and it lands on the feed: nothing was registered, so the code must NOT carry the new-account marker.
        Assert.DoesNotContain("secure-your-account", finished.Headers.Location!.OriginalString, StringComparison.Ordinal);
    }

    /// #6673 / DEC-159 — a number nobody holds yet registers through Telegram and goes straight on (the «secure your
    /// account» screen is retired). With no intent that is «Актуальне»; with one, the door's intent — written by the
    /// door's own GET before the browser ever left for Telegram — routes the first screen, and is spent.
    [Theory]
    [InlineData(null, "/me/feed?fos_evt=signup_complete")]
    [InlineData("host", "/onboarding/host?fos_evt=signup_complete&fos_ep_intent=host")]
    public async Task ANewAccount_GoesStraightOn_CarryingTheDoorsIntent(string? intent, string expected)
    {
        var telegramUserId = TelegramUserId + (intent is null ? 60 : 61);
        var phone = intent is null ? "+380671230060" : "+380671230061";

        using var client = NewClient();
        if (intent is not null)
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/account/sign-in?intent={intent}")).StatusCode);

        var started = await client.PostAsync(Start, Empty());
        var waiting = started.Headers.Location!.OriginalString;
        var page = await (await client.GetAsync(waiting)).Content.ReadAsStringAsync();
        var complete = SoleCompleteLink(page);
        var number = ConfirmationNumberOn(page);

        await PressStartInTelegramAsync(client, CodeOf(waiting), telegramUserId);
        await SendConfirmationNumberAsync(client, number, telegramUserId);
        await ShareContactAsync(client, phone, telegramUserId);

        var finished = await client.GetAsync(complete);

        Assert.Equal(HttpStatusCode.Redirect, finished.StatusCode);
        Assert.Equal(expected, finished.Headers.Location!.OriginalString);
        using var scope = _factory.Services.CreateScope();
        var created = await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>()
            .FindByNameAsync(AccountPhoneKey.Create(phone).Value);
        Assert.NotNull(created);
        Assert.Null(created!.TenantId);
        Assert.Equal((3, 2), (created.AcceptedTermsVersion, created.AcceptedPolicyVersion));
    }

    /// #5397 — the deliberately narrow half. An account that already verifies with a DIFFERENT Telegram
    /// account is a number that has moved between Telegram accounts; adopting it silently would also be
    /// a takeover path for anyone who acquires a recycled number, so the door refuses until that is
    /// decided on purpose.
    [Fact]
    public async Task AnAccountAlreadyBoundToAnotherTelegramAccount_IsNotAdopted()
    {
        const long ownerTelegramId = TelegramUserId + 88;
        const long strangerTelegramId = TelegramUserId + 89;
        const string phone = "+380671230088";
        await CreateBoundAccountAsync(phone, ownerTelegramId);

        using var client = NewClient();
        var started = await client.PostAsync(Start, Empty());
        var waiting = started.Headers.Location!.OriginalString;
        var page = await (await client.GetAsync(waiting)).Content.ReadAsStringAsync();
        var complete = SoleCompleteLink(page);
        var number = ConfirmationNumberOn(page);

        await PressStartInTelegramAsync(client, CodeOf(waiting), strangerTelegramId);
        await SendConfirmationNumberAsync(client, number, strangerTelegramId);
        await ShareContactAsync(client, phone, strangerTelegramId);

        var finished = await client.GetAsync(complete);

        // No session for the stranger. Asserted as the ABSENCE of an identity cookie rather than as a
        // status code, because the completion endpoint redirects either way.
        Assert.DoesNotContain(
            finished.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [],
            cookie => cookie.StartsWith(".AspNetCore.Identity.Application", StringComparison.Ordinal));
    }

    /// #5400 — the case #5397's lookup cannot see. An account created before #5135 keeps an
    /// email-shaped UserName while holding the number in PhoneNumber, so it is invisible to
    /// FindByNameAsync while holding the very number Telegram vouches for. Creating a second account
    /// there is worse than refusing: the person lands in an empty account while their real one still
    /// answers to the same number, and nothing reports it.
    ///
    /// BOTH confirmation states are exercised, and the unconfirmed one is not a completeness exercise —
    /// it is the shape that actually exists. Measured on prod 2026-09-08: all six accounts carrying a
    /// phone under an email-shaped UserName have PhoneNumberConfirmed = false, including the one this
    /// defect had already duplicated. A guard narrowed to the confirmed case would fire on nothing,
    /// pass a confirmed-only test, and leave prod exactly as it was.
    ///
    /// Asserted by COUNTING accounts, not by reading the redirect: a duplicate is invisible from the
    /// browser — the sign-in succeeds either way, which is exactly why this shipped unnoticed.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task APhoneHeldByAnEmailKeyedAccount_DoesNotProduceASecondAccount(bool confirmed)
    {
        var telegramUserId = TelegramUserId + (confirmed ? 99 : 98);
        var phone = confirmed ? "+380671230099" : "+380671230098";
        await CreateEmailKeyedAccountHoldingPhoneAsync(
            confirmed ? "legacy.confirmed@example.com" : "legacy.unconfirmed@example.com", phone, confirmed);

        var before = await CountAccountsWithPhoneAsync(phone);
        Assert.Equal(1, before);

        // The fixture is the premise, so it is asserted rather than assumed: read back from a FRESH
        // scope that the legacy row carries the confirmation state this case is about and really is not
        // keyed by the phone. A helper whose Update silently did not stick would make the guard
        // correctly do nothing, and the test would then be measuring the fixture instead of the code.
        using (var check = _factory.Services.CreateScope())
        {
            var us = check.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var key = AccountPhoneKey.Create(phone).Value;
            var legacy = us.Users.Single(u => u.PhoneNumber == key);
            Assert.Equal(confirmed, legacy.PhoneNumberConfirmed);
            Assert.NotEqual(key, legacy.UserName);
            Assert.Null(await us.FindByNameAsync(key));
        }

        using var client = NewClient();
        var started = await client.PostAsync(Start, Empty());
        var waiting = started.Headers.Location!.OriginalString;
        var page = await (await client.GetAsync(waiting)).Content.ReadAsStringAsync();
        var number = ConfirmationNumberOn(page);

        await PressStartInTelegramAsync(client, CodeOf(waiting), telegramUserId);
        await SendConfirmationNumberAsync(client, number, telegramUserId);
        await ShareContactAsync(client, phone, telegramUserId);

        // The whole point: still ONE account holding that number.
        Assert.Equal(1, await CountAccountsWithPhoneAsync(phone));
    }

    /// The shape #5135 left behind: the phone lives in PhoneNumber while UserName is still the email.
    /// Not producible through any door today — only through an account that predates it. Confirmation
    /// is a parameter because both states occur: ActorPhoneVerification (#4788) confirms, a number typed
    /// at registration does not, and prod carries only the latter.
    private async Task CreateEmailKeyedAccountHoldingPhoneAsync(string email, string phone, bool confirmed)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create(phone));
        var created = await users.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));

        // Rename AFTER creation, because CreatePlatformUser cannot construct a non-phone key at all
        // (#5135 made that impossible on purpose) — the legacy row is reached by editing, not building.
        user.UserName = email;
        user.NormalizedUserName = email.ToUpperInvariant();
        user.Email = email;
        user.PhoneNumber = AccountPhoneKey.Create(phone).Value;
        user.PhoneNumberConfirmed = confirmed;
        var updated = await users.UpdateAsync(user);
        Assert.True(updated.Succeeded, string.Join("; ", updated.Errors.Select(e => e.Description)));
    }

    private async Task<int> CountAccountsWithPhoneAsync(string phone)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var key = AccountPhoneKey.Create(phone).Value;
        return users.Users.Count(u => u.PhoneNumber == key || u.UserName == key);
    }

    /// An account that exists and is keyed by the phone, with NO Telegram binding — the shape
    /// <see cref="CreateBoundAccountAsync"/> cannot produce, and the one #5397 is about.
    private async Task<FlowOSUser> CreateUnboundAccountAsync(string phone)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create(phone));
        user.PhoneNumberConfirmed = true;

        var created = await users.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));
        return user;
    }

    /// The contact as Telegram sends it: `contact.user_id` equals the sender, which is the guarantee
    /// TelegramVouchedPhone rests on — a contact for somebody else carries a different id and vouches
    /// for nothing.
    private async Task ShareContactAsync(HttpClient client, string phone, long telegramUserId)
    {
        var payload = string.Concat(
            "{\"update_id\":2,\"message\":{\"message_id\":2,\"date\":1,",
            "\"from\":{\"id\":", telegramUserId, ",\"is_bot\":false,\"first_name\":\"P\"},",
            "\"chat\":{\"id\":", telegramUserId, ",\"type\":\"private\"},",
            "\"contact\":{\"phone_number\":\"", phone, "\",\"first_name\":\"P\",\"user_id\":", telegramUserId, "}}}");

        var request = new HttpRequestMessage(HttpMethod.Post, Webhook)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("X-Telegram-Bot-Api-Secret-Token", "test-secret");

        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<FlowOSUser> CreateBoundAccountAsync(string phone, long telegramUserId)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create(phone));
        user.PhoneNumberConfirmed = true;

        var created = await users.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));

        var bindings = scope.ServiceProvider.GetRequiredService<IPlatformTelegramBindingRepository>();
        var now = DateTimeOffset.UtcNow;
        var binding = PlatformTelegramBinding.Issue(PlatformActorId.From(user.Id), PlatformTelegramBinding.NewCode(), now);
        binding.Activate(telegramUserId, telegramChatId: telegramUserId, now);

        await bindings.AddAsync(binding, CancellationToken.None);
        await bindings.SaveChangesAsync(CancellationToken.None);

        Assert.True(binding.IsActive);
        return user;
    }
}

/// <summary>
/// Like <see cref="SignInDoorChannelWebFactory"/>, with one difference that matters: the Telegram
/// context is in memory too, so a sign-in code MINTED by one request is still there for the webhook and
/// the completion to find. That sibling deliberately fakes the binding port and never persists a code,
/// which is right for what it measures (the door's channel choice) and useless here.
/// </summary>
public sealed class TelegramSignInDoorWebFactory : WebApplicationFactory<Program>
{
    private readonly string _dbSeed = "tg-signin-door-" + Guid.NewGuid().ToString("N");

    public CapturingPlatformTelegramBotSender Bot { get; } = new();

    /// #5322 — the key's own branch must never buy an SMS (DEC-122 (channel order reversed by DEC-152) ruling 3: the person chose Telegram,
    /// and the alternative is one key away on the door). That is an ABSENCE, so it needs a sender that
    /// would have recorded the send had one happened; the real one is unconfigured under Test and would
    /// make the assertion pass for the wrong reason.
    public SwitchableSmsSender Sms { get; } = new();
    public InMemoryPlatformTelegramBindingRepository Bindings { get; } = new();

    private static readonly Dictionary<string, string?> FakeConfiguration =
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
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(
            FakeConfiguration.Concat(new Dictionary<string, string?>
            {
                ["Telegram:PlatformBot:BotToken"] = "test-token",
                ["Release:Account:TelegramSignIn"] = "true",
                ["Telegram:PlatformBot:WebhookToken"] = "test-webhook",
                ["Telegram:PlatformBot:WebhookSecret"] = "test-secret",
                ["Telegram:PlatformBot:BotUsername"] = "flowos_test_bot",
            })));

        builder.ConfigureTestServices(services =>
        {
            // This host has no ContentHub database; the resolver over it is covered by the booking door tests.
            services.RemoveAll<FlowOS.Web.Booking.IPlatformConsentResolver>();
            services.AddSingleton<FlowOS.Web.Booking.IPlatformConsentResolver, EditionsInForce>();
            var inMemoryProvider = new ServiceCollection()
                .AddEntityFrameworkInMemoryDatabase()
                .BuildServiceProvider();

            SwapForInMemory<PlatformDbContext>(services, inMemoryProvider, _dbSeed);
            SwapForInMemory<RelationshipsDbContext>(services, inMemoryProvider, _dbSeed);
            SwapForInMemory<TelegramDbContext>(services, inMemoryProvider, _dbSeed);

            services.RemoveAll<ISmsSender>();
            services.AddSingleton<ISmsSender>(Sms);

            services.RemoveAll<IPlatformTelegramBotSender>();
            services.AddSingleton<IPlatformTelegramBotSender>(Bot);

            services.RemoveAll<IPlatformTelegramBindingRepository>();
            services.AddSingleton<IPlatformTelegramBindingRepository>(Bindings);

            services.AddSingleton<IDataProtectionProvider, EphemeralDataProtectionProvider>();
        });
    }
}
