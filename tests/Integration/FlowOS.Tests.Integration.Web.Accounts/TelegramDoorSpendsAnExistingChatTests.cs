// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #5322 — the door's PRIMARY key spends the Telegram chat a person already has, instead of sending them
/// to the bot again on every sign-in.
/// </summary>
/// <remarks>
/// <para>DEC-122 (channel order reversed by DEC-152) ruling 5 has done this for the SMS alternative since #5292. The key the door leads with
/// never asked the question, so a returning person made a round trip to Telegram every time — #5322's
/// points 2, 3 and 4 (the bot «has to be added» again, a tab per attempt, and a lost way back) are that
/// one cause wearing three symptoms.</para>
///
/// <para>Every test here is paired with its control, for the reason the #5292 suite states: the
/// interesting assertions are ABSENCES — no message was sent, no SMS was bought — and an absence passes
/// for every reason it could occur, including a door that did nothing at all.</para>
///
/// <para><b>The enumeration test is the load-bearing one.</b> The channel is chosen from a fact about the
/// account, so if the CHOICE were visible the door would answer both questions it must not (#5249):
/// whether the number is registered, and whether that person uses Telegram. That is why the fix could
/// not simply send a bound person to the code screen and everyone else to the waiting screen.</para>
/// </remarks>
public sealed class TelegramDoorSpendsAnExistingChatTests : IClassFixture<TelegramSignInDoorWebFactory>
{
    private const string TelegramStart = "/account/telegram-signin/start";
    private const string DoorConfirm = "/account/sign-in/phone/confirm";

    private readonly TelegramSignInDoorWebFactory _factory;

    public TelegramDoorSpendsAnExistingChatTests(TelegramSignInDoorWebFactory factory)
    {
        _factory = factory;
        _factory.Sms.Sent.Clear();
        _factory.Sms.IsConfigured = true;
        _factory.Bot.Sent.Clear();
        _factory.Bot.FailSends = false;
        _factory.Bot.IsConfigured = true;
    }

    // The behaviour the issue exists for: a person whose chat the bot can already reach never has to open
    // Telegram at all.
    [Fact]
    public async Task ABoundNumber_IsSentACodeIntoTheChatItAlreadyHas()
    {
        var key = AccountPhoneKey.Create("+380671235101");
        const long ChatId = 910_001;
        await CreateAccountAsync(key, telegramChatId: ChatId);

        using var client = NewClient();
        var response = await PostAsync(client, TelegramStart, ("PhoneNumber", key.Value));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/account/telegram-signin/waiting", response.Headers.Location!.OriginalString);

        var message = Assert.Single(_factory.Bot.Sent, m => m.ChatId == ChatId);
        Assert.Matches(@"\d{6}", message.Text);
    }

    // The control that gives the test above its meaning: the same endpoint, the same request shape, an
    // account with no binding — nothing is sent, and the person still lands on the waiting page where the
    // deep link is. Without this, a door that had stopped sending anything would pass the test above.
    [Fact]
    public async Task ANumberWithNoBinding_IsSentNothing_AndStillReachesTheWaitingPage()
    {
        var key = AccountPhoneKey.Create("+380671235102");
        await CreateAccountAsync(key, telegramChatId: null);

        using var client = NewClient();
        var response = await PostAsync(client, TelegramStart, ("PhoneNumber", key.Value));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/account/telegram-signin/waiting", response.Headers.Location!.OriginalString);
        Assert.Empty(_factory.Bot.Sent);
    }

    // This branch must never buy an SMS. The person pressed the key that says TELEGRAM, the deep link is
    // still in front of them on the waiting page, and the SMS alternative is one key away on the door —
    // so an SMS here would be the server picking a channel over their head, which DEC-122 ruling 3
    // forbids. The bound case is included to prove the assertion is not passing because nothing happened.
    [Fact]
    public async Task NeitherBranchOfThisKeyEverBuysAnSms()
    {
        var bound = AccountPhoneKey.Create("+380671235103");
        var unbound = AccountPhoneKey.Create("+380671235104");
        await CreateAccountAsync(bound, telegramChatId: 910_003);
        await CreateAccountAsync(unbound, telegramChatId: null);

        using var boundClient = NewClient();
        using var unboundClient = NewClient();
        await PostAsync(boundClient, TelegramStart, ("PhoneNumber", bound.Value));
        await PostAsync(unboundClient, TelegramStart, ("PhoneNumber", unbound.Value));

        Assert.Empty(_factory.Sms.Sent);
        Assert.Single(_factory.Bot.Sent, m => m.ChatId == 910_003);
    }

    // #5249, and the constraint that decided the whole shape of this change. Three numbers, three
    // different fates, one answer.
    [Fact]
    public async Task TheKeyAnswersIdentically_WithABinding_WithoutOne_AndForANumberNobodyRegistered()
    {
        var bound = AccountPhoneKey.Create("+380671235105");
        var unbound = AccountPhoneKey.Create("+380671235106");
        var unknown = AccountPhoneKey.Create("+380679995101");
        await CreateAccountAsync(bound, telegramChatId: 910_005);
        await CreateAccountAsync(unbound, telegramChatId: null);

        using var boundClient = NewClient();
        using var unboundClient = NewClient();
        using var unknownClient = NewClient();
        var boundResponse = await PostAsync(boundClient, TelegramStart, ("PhoneNumber", bound.Value));
        var unboundResponse = await PostAsync(unboundClient, TelegramStart, ("PhoneNumber", unbound.Value));
        var unknownResponse = await PostAsync(unknownClient, TelegramStart, ("PhoneNumber", unknown.Value));

        Assert.Equal(boundResponse.StatusCode, unboundResponse.StatusCode);
        Assert.Equal(boundResponse.StatusCode, unknownResponse.StatusCode);

        // Compared with the minted code removed: it is a fresh random value on every request, so leaving
        // it in would make three identical answers look different for a reason that carries no signal.
        var boundLocation = WithoutCode(boundResponse.Headers.Location!.OriginalString);
        Assert.Equal(boundLocation, WithoutCode(unboundResponse.Headers.Location!.OriginalString));
        Assert.Equal(boundLocation, WithoutCode(unknownResponse.Headers.Location!.OriginalString));

        // The premise the equality above is worth anything under: the three really did take different
        // paths inside. If all three had done the same thing, "indistinguishable" would be true for a
        // reason this change did not cause.
        Assert.Single(_factory.Bot.Sent, m => m.ChatId == 910_005);
        Assert.Empty(_factory.Sms.Sent);
    }

    // A REVOKED binding is not a channel — the same rule the SMS branch already keeps. A lookup that read
    // only `ActivatedAtUtc` would deliver a sign-in code into a chat the person deliberately disconnected.
    [Fact]
    public async Task ARevokedBinding_IsNotAChannel_AndNothingIsSent()
    {
        var key = AccountPhoneKey.Create("+380671235107");
        await CreateAccountAsync(key, telegramChatId: 910_007, revoked: true);

        using var client = NewClient();
        await PostAsync(client, TelegramStart, ("PhoneNumber", key.Value));

        Assert.Empty(_factory.Bot.Sent);
        Assert.Empty(_factory.Sms.Sent);
    }

    // The end of the cheap path, driven the whole way: the code the bot delivered is verified by the
    // door's ORDINARY step two — which does not know it was submitted from the waiting page — and issues
    // the auth cookie. This is what «the person never opens Telegram» actually means.
    [Fact]
    public async Task ACodeSentIntoTheExistingChat_SignsThePersonIn_FromTheWaitingPagesOwnForm()
    {
        var key = AccountPhoneKey.Create("+380671235108");
        const long ChatId = 910_008;
        await CreateAccountAsync(key, telegramChatId: ChatId);

        using var client = NewClient();
        await PostAsync(client, TelegramStart, ("PhoneNumber", key.Value));

        var code = SoleCodeSentToChat(ChatId);
        var confirm = await PostAsync(client, DoorConfirm, ("Code", code));

        Assert.Equal(HttpStatusCode.Redirect, confirm.StatusCode);
        Assert.DoesNotContain("error=", confirm.Headers.Location!.OriginalString);
        Assert.Contains(confirm.Headers.GetValues("Set-Cookie"),
            cookie => cookie.StartsWith(".AspNetCore.Identity.Application", StringComparison.Ordinal));
    }

    // The number is an optimisation for this endpoint, never an input it needs — so a request without one
    // must still mint a code and hand the browser the waiting page. Its own test because the natural way
    // to read a form field here, a `[FromForm]` parameter, is REQUIRED even when its type is nullable:
    // that shape answers 400 to exactly this request, and 400 at the only door in the product is the
    // failure nobody would attribute to a convenience feature.
    [Fact]
    public async Task ARequestWithNoFormAtAll_StillMintsACodeAndReachesTheWaitingPage()
    {
        using var client = NewClient();
        var response = await client.PostAsync(TelegramStart, content: null);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/account/telegram-signin/waiting", response.Headers.Location!.OriginalString);
        Assert.Empty(_factory.Bot.Sent);
    }

    // A bot that refuses the send must not change what the person sees: the waiting page's deep link is
    // still their way through, and the answer stays the answer every other number gets.
    [Fact]
    public async Task AChatTheBotCannotReach_ChangesNothingTheCallerCanSee()
    {
        var bound = AccountPhoneKey.Create("+380671235109");
        var unknown = AccountPhoneKey.Create("+380679995102");
        await CreateAccountAsync(bound, telegramChatId: 910_009);

        _factory.Bot.FailSends = true;

        using var boundClient = NewClient();
        using var unknownClient = NewClient();
        var boundResponse = await PostAsync(boundClient, TelegramStart, ("PhoneNumber", bound.Value));
        var unknownResponse = await PostAsync(unknownClient, TelegramStart, ("PhoneNumber", unknown.Value));

        Assert.Equal(
            WithoutCode(unknownResponse.Headers.Location!.OriginalString),
            WithoutCode(boundResponse.Headers.Location!.OriginalString));
        Assert.DoesNotContain("error=", boundResponse.Headers.Location!.OriginalString);

        // And no SMS was bought to paper over it — this key does not choose channels (ruling 3).
        Assert.Empty(_factory.Sms.Sent);
    }

    // Found while writing this change, in this change's own first draft. The endpoint seals the posted
    // ReturnUrl into the pending-registration cookie, and step two redirects to that value DIRECTLY,
    // trusting whoever sealed it — so the sanitizer used here is the only thing between a form field and
    // an off-site redirect on the auth surface. The first draft used a local copy that accepted
    // `//host`: it starts with '/' and is a well-formed relative URI, and browsers resolve it off-site.
    [Fact]
    public async Task AProtocolRelativeReturnUrl_NeverSurvivesIntoThePostSignInRedirect()
    {
        var key = AccountPhoneKey.Create("+380671235110");
        const long ChatId = 910_010;
        await CreateAccountAsync(key, telegramChatId: ChatId);

        using var client = NewClient();
        await PostAsync(client, TelegramStart, ("PhoneNumber", key.Value), ("ReturnUrl", "//evil.example/take"));

        var confirm = await PostAsync(client, DoorConfirm, ("Code", SoleCodeSentToChat(ChatId)));
        var landed = confirm.Headers.Location!.OriginalString;

        // The positive half, in the same test: the sign-in really did succeed, so this is a redirect the
        // person actually receives rather than a refusal that would pass the assertion for free.
        Assert.Contains(confirm.Headers.GetValues("Set-Cookie"),
            cookie => cookie.StartsWith(".AspNetCore.Identity.Application", StringComparison.Ordinal));
        Assert.DoesNotContain("evil.example", landed);
        Assert.StartsWith("/", landed);
        Assert.False(landed.StartsWith("//", StringComparison.Ordinal), $"Off-site redirect: {landed}");
    }

    private static string WithoutCode(string location) =>
        Regex.Replace(location, @"[?&]code=[^&]*", string.Empty);

    private string SoleCodeSentToChat(long chatId)
    {
        var message = Assert.Single(_factory.Bot.Sent, m => m.ChatId == chatId);
        var match = Regex.Match(message.Text, @"\d{6}");
        Assert.True(match.Success, $"No code found in the bot message: {message.Text}");
        return match.Value;
    }

    // #7319 3a-1 — the «Telegram» row of the sheet over a public page posts where the person was, and the start
    // keeps it in a cookie so that the completion can send them back there (the door itself posts none).
    [Fact]
    public async Task AReturnUrl_IsRememberedInACookie_ForTheCompletionToUse()
    {
        using var client = NewClient();
        var response = await PostAsync(client, TelegramStart, ("ReturnUrl", "/s/demo/book/abc"));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains(SetCookies(response), c => c.StartsWith("flowos-tg-return=%2Fs%2Fdemo%2Fbook%2Fabc;", StringComparison.Ordinal));
    }

    // The control: the door's own post carries no return address, and then no cookie holds a value — an expired
    // header that clears a stale one is not a remembered address.
    [Fact]
    public async Task WithoutAReturnUrl_NothingIsRemembered()
    {
        using var client = NewClient();
        var response = await PostAsync(client, TelegramStart, ("PhoneNumber", "+380671235199"));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.DoesNotContain(SetCookies(response), c => c.StartsWith("flowos-tg-return=", StringComparison.Ordinal) && !c.StartsWith("flowos-tg-return=;", StringComparison.Ordinal));
        Assert.Contains(SetCookies(response), c => c.StartsWith("flowos-tg-signin=", StringComparison.Ordinal));
    }

    // A protocol-relative address resolves off-site; the cookie must hold the sanitizer's answer, never the input.
    [Fact]
    public async Task AnOffSiteReturnUrl_IsNeverRemembered()
    {
        using var client = NewClient();
        var response = await PostAsync(client, TelegramStart, ("ReturnUrl", "//evil.example/take"));

        var cookies = SetCookies(response);
        Assert.DoesNotContain(cookies, c => c.Contains("evil", StringComparison.Ordinal));
        Assert.Contains(cookies, c => c.StartsWith("flowos-tg-return=%2Fme%2Ffeed;", StringComparison.Ordinal));
    }

    private static IReadOnlyList<string> SetCookies(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values) ? values.ToList() : [];

    /// Each test arrives from its own address — this door carries its OWN rate-limit policy
    /// (`telegram-signin`), and a suite sharing one caller would start measuring the limiter.
    private HttpClient NewClient()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("CF-Connecting-IP", $"203.0.115.{Interlocked.Increment(ref _callerSeed) % 250 + 1}");
        return client;
    }

    private static int _callerSeed;

    private static Task<HttpResponseMessage> PostAsync(
        HttpClient client, string path, params (string Key, string Value)[] fields) =>
        client.PostAsync(path, new FormUrlEncodedContent(
            fields.Select(f => new KeyValuePair<string, string>(f.Key, f.Value))));

    /// The shape `TelegramSignInRegistration` produces: an account keyed on the number, with no password
    /// and no email, and — when <paramref name="telegramChatId"/> is given — the binding issued with it.
    private async Task CreateAccountAsync(AccountPhoneKey key, long? telegramChatId, bool revoked = false)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = FlowOSUser.CreatePlatformUser(key);
        user.PhoneNumberConfirmed = true;

        var created = await users.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));

        if (telegramChatId is null)
            return;

        var bindings = scope.ServiceProvider.GetRequiredService<IPlatformTelegramBindingRepository>();
        var now = DateTimeOffset.UtcNow;

        var binding = PlatformTelegramBinding.Issue(PlatformActorId.From(user.Id), PlatformTelegramBinding.NewCode(), now);
        binding.Activate(telegramUserId: telegramChatId.Value, telegramChatId: telegramChatId.Value, now);
        if (revoked)
            binding.Revoke(now);

        await bindings.AddAsync(binding, CancellationToken.None);
        await bindings.SaveChangesAsync(CancellationToken.None);

        // The premise, asserted rather than assumed — a binding that is not what this test thinks it is
        // would make every assertion below measure something else.
        Assert.Equal(!revoked, binding.IsActive);
    }
}
