// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Telegram;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// DEC-432 (#12166, layer 4) — with <c>Release.Account.KeyWithoutPhone</c> on, a Telegram id nobody holds is born as an account keyed
/// <c>tg-&lt;id&gt;</c> once the confirmation number arrives: the bot asks for no contact, and the browser goes to the new-account name gate.
/// Each test is walked through the raw webhook as Telegram delivers it, and the flag-off twin runs the identical walk to prove the contact is
/// still asked there — so «no contact was asked» cannot pass for a bot that simply said nothing.
/// </summary>
public sealed class TelegramBirthByIdTests : IClassFixture<TelegramBirthByIdTests.Factory>
{
    private const string Start = "/account/telegram-signin/start";
    private const string Webhook = "/telegram/platform-webhook/test-webhook";

    private readonly Factory _fixture;

    public TelegramBirthByIdTests(Factory fixture)
    {
        _fixture = fixture;
        _fixture.Inner.Bot.Sent.Clear();
        _fixture.Inner.Bot.ContactRequests.Clear();
        _fixture.Inner.Bindings.FailSaves = false;
    }

    public sealed class Factory : IDisposable
    {
        public Factory() =>
            FlagOn = Inner.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?> { ["Release:Account:KeyWithoutPhone"] = "true" })));

        public TelegramSignInDoorWebFactory Inner { get; } = new();

        public WebApplicationFactory<Program> FlagOn { get; }

        public void Dispose()
        {
            FlagOn.Dispose();
            Inner.Dispose();
        }
    }

    [Fact]
    public async Task ANewTelegramId_IsBornAsItsOwnKey_WithNoContactAsked_AndGoesToTheNameGate()
    {
        const long telegramUserId = 880_001;
        using var client = NewClient(_fixture.FlagOn);

        var complete = await SignInThroughTheBotAsync(client, telegramUserId);
        var finished = await client.GetAsync(complete);

        Assert.Empty(_fixture.Inner.Bot.ContactRequests);
        Assert.Contains(_fixture.Inner.Bot.Sent, m => m.ChatId == telegramUserId && m.Text == PlatformTelegramReplies.SignedIn);

        Assert.Equal(HttpStatusCode.Redirect, finished.StatusCode);
        Assert.StartsWith("/settings?active=profile&gate=new-account", finished.Headers.Location!.OriginalString, StringComparison.Ordinal);
        Assert.Contains(finished.Headers.GetValues("Set-Cookie"),
            cookie => cookie.StartsWith(".AspNetCore.Identity.Application", StringComparison.Ordinal));

        var user = await FindByKeyAsync(_fixture.FlagOn, telegramUserId);
        Assert.NotNull(user);
        Assert.Equal(AccountKeyKind.Telegram, user!.KeyKind);
        Assert.Null(user.PhoneNumber);
        Assert.Null(user.TenantId);
        var binding = await _fixture.Inner.Bindings.FindActiveByTelegramUserIdAsync(telegramUserId, CancellationToken.None);
        Assert.Equal(user.Id, binding?.ActorId.Value);
    }

    // The second visit: the binding the birth activated is the way back in, so the same id signs into the same account and makes no second one.
    [Fact]
    public async Task TheSameTelegramId_SignsInAgain_ToTheSameAccount()
    {
        const long telegramUserId = 880_002;
        using (var first = NewClient(_fixture.FlagOn))
            await first.GetAsync(await SignInThroughTheBotAsync(first, telegramUserId));
        var born = await FindByKeyAsync(_fixture.FlagOn, telegramUserId);
        Assert.NotNull(born);

        using var again = NewClient(_fixture.FlagOn);
        var finished = await again.GetAsync(await SignInThroughTheBotAsync(again, telegramUserId));

        Assert.Equal(HttpStatusCode.Redirect, finished.StatusCode);
        Assert.Equal("/me/feed", finished.Headers.Location!.OriginalString);
        using var scope = _fixture.FlagOn.Services.CreateScope();
        var key = FlowOSUser.TelegramKey(telegramUserId);
        Assert.Single(scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().Users, u => u.UserName == key);
    }

    // DEC-432 item 9 — a key with no binding (the account disconnected it) is not adopted and not doubled: refused, in the bot's words.
    [Fact]
    public async Task AnIdThatIsAlreadyAKey_WithNoBinding_IsRefused_AndNoSecondAccountIsMade()
    {
        const long telegramUserId = 880_003;
        using (var scope = _fixture.FlagOn.Services.CreateScope())
        {
            var created = await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>()
                .CreateAsync(FlowOSUser.CreateTelegramKeyedUser(telegramUserId));
            Assert.True(created.Succeeded);
        }

        using var client = NewClient(_fixture.FlagOn);
        var finished = await client.GetAsync(await SignInThroughTheBotAsync(client, telegramUserId));

        Assert.Contains(_fixture.Inner.Bot.Sent,
            m => m.ChatId == telegramUserId && m.Text == PlatformTelegramReplies.TelegramIsAnotherAccountsKey);
        Assert.DoesNotContain(
            finished.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [],
            cookie => cookie.StartsWith(".AspNetCore.Identity.Application", StringComparison.Ordinal));
        using var after = _fixture.FlagOn.Services.CreateScope();
        var key = FlowOSUser.TelegramKey(telegramUserId);
        Assert.Single(after.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().Users, u => u.UserName == key);
    }

    // Review of #12176 — a birth that fails after the account exists is undone: an account keyed by the id with no binding would refuse this
    // Telegram forever. The person is told the link did not work and can start again.
    [Fact]
    public async Task ABirthWhoseBindingIsNotSaved_IsUndone_AndLeavesNoKeyedAccount()
    {
        const long telegramUserId = 880_005;
        using var client = NewClient(_fixture.FlagOn);
        _fixture.Inner.Bindings.FailSaves = true;

        await SignInThroughTheBotAsync(client, telegramUserId);

        Assert.Contains(_fixture.Inner.Bot.Sent, m => m.ChatId == telegramUserId && m.Text == PlatformTelegramReplies.LinkNotUsable);
        Assert.Null(await FindByKeyAsync(_fixture.FlagOn, telegramUserId));
    }

    // #12209 — the same birth for a person Telegram vouched for through «Log In With Telegram»: no code to resolve. The chat is written only when bot_access was granted.
    [Fact]
    public async Task AnOidcBirth_WithBotAccess_MakesTheKeyedAccount_AndItsBinding()
    {
        const long telegramUserId = 880_011;

        var outcome = await BirthByOidcAsync(telegramUserId, chatId: telegramUserId);

        Assert.Equal(TelegramSignInOutcome.Completed, outcome);
        var user = await FindByKeyAsync(_fixture.FlagOn, telegramUserId);
        Assert.NotNull(user);
        Assert.Equal(AccountKeyKind.Telegram, user!.KeyKind);
        Assert.Equal((3, 2), (user.AcceptedTermsVersion, user.AcceptedPolicyVersion));
        var binding = await _fixture.Inner.Bindings.FindActiveByTelegramUserIdAsync(telegramUserId, CancellationToken.None);
        Assert.Equal(user.Id, binding?.ActorId.Value);
    }

    [Fact]
    public async Task AnOidcBirth_WithoutBotAccess_MakesTheAccount_AndNoBinding()
    {
        const long telegramUserId = 880_012;

        var outcome = await BirthByOidcAsync(telegramUserId, chatId: null);

        Assert.Equal(TelegramSignInOutcome.Completed, outcome);
        Assert.NotNull(await FindByKeyAsync(_fixture.FlagOn, telegramUserId));
        Assert.Null(await _fixture.Inner.Bindings.FindActiveByTelegramUserIdAsync(telegramUserId, CancellationToken.None));
    }

    [Fact]
    public async Task AnOidcBirth_OfAnIdThatIsAlreadyAKey_IsRefused_AndNoSecondAccountIsMade()
    {
        const long telegramUserId = 880_013;
        Assert.Equal(TelegramSignInOutcome.Completed, await BirthByOidcAsync(telegramUserId, chatId: null));

        var again = await BirthByOidcAsync(telegramUserId, chatId: telegramUserId);

        Assert.Equal(TelegramSignInOutcome.Refused, again);
        using var scope = _fixture.FlagOn.Services.CreateScope();
        var key = FlowOSUser.TelegramKey(telegramUserId);
        Assert.Single(scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().Users, u => u.UserName == key);
    }

    // #12539 — Telegram's own name names the account; with none it is the placeholder the name gate replaces.
    [Theory]
    [InlineData(880_014L, "Ірина Мороз", "Ірина Мороз")]
    [InlineData(880_015L, null, "Новий учасник")]
    public async Task AnOidcBirth_IsNamedByTelegram_OrByThePlaceholder(long telegramUserId, string? name, string expected)
    {
        var previous = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo("uk");
        try
        {
            Assert.Equal(TelegramSignInOutcome.Completed, await BirthByOidcAsync(telegramUserId, chatId: null, name));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = previous;
        }

        var user = await FindByKeyAsync(_fixture.FlagOn, telegramUserId);
        using var scope = _fixture.FlagOn.Services.CreateScope();
        var profile = await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Relationships.Application.Queries.IStudentProfileRepository>()
            .FindByActorAsync(PlatformActorId.From(user!.Id), CancellationToken.None);
        Assert.Equal(expected, profile?.DisplayName);
    }

    private async Task<TelegramSignInOutcome> BirthByOidcAsync(long telegramUserId, long? chatId, string? name = null)
    {
        using var scope = _fixture.FlagOn.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ITelegramSignInRegistration>()
            .BirthByOidcAsync(telegramUserId, chatId, name, CancellationToken.None);
    }

    // The control: the flag off, the identical walk — the bot asks for the contact and no tg- account appears.
    [Fact]
    public async Task WithTheFlagOff_TheBotStillAsksForTheContact_AndBirthsNothing()
    {
        const long telegramUserId = 880_004;
        using var client = NewClient(_fixture.Inner);

        await SignInThroughTheBotAsync(client, telegramUserId);

        Assert.Equal([telegramUserId], _fixture.Inner.Bot.ContactRequests);
        Assert.Null(await FindByKeyAsync(_fixture.Inner, telegramUserId));
    }

    /// The browser's half (the door and its waiting page) and the bot's half (the start code and the number), returning the completion link.
    private static async Task<string> SignInThroughTheBotAsync(HttpClient client, long telegramUserId)
    {
        var started = await client.PostAsync(Start, new FormUrlEncodedContent([]));
        var waiting = started.Headers.Location!.OriginalString;
        var page = await (await client.GetAsync(waiting)).Content.ReadAsStringAsync();
        var complete = Regex.Match(page, "href=\"(?<url>/account/telegram-signin/complete\\?code=[^\"]+)\"").Groups["url"].Value;
        var number = Regex.Match(page, "class=\"tg-confirm-digits\"[^>]*>(?<n>[0-9]{2})<").Groups["n"].Value;
        Assert.NotEmpty(complete);
        Assert.NotEmpty(number);

        var code = Uri.UnescapeDataString(Regex.Match(waiting, @"code=(?<c>[^&]+)").Groups["c"].Value);
        await SendInTelegramAsync(client, "/start " + code, telegramUserId);
        await SendInTelegramAsync(client, number, telegramUserId);
        return WebUtility.HtmlDecode(complete);
    }

    private static async Task SendInTelegramAsync(HttpClient client, string text, long telegramUserId)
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
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(request)).StatusCode);
    }

    private static async Task<FlowOSUser?> FindByKeyAsync(WebApplicationFactory<Program> factory, long telegramUserId)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>()
            .FindByNameAsync(FlowOSUser.TelegramKey(telegramUserId));
    }

    private static int _callerSeed;

    private static HttpClient NewClient(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("CF-Connecting-IP", $"203.0.116.{Interlocked.Increment(ref _callerSeed) % 250 + 1}");
        return client;
    }
}
