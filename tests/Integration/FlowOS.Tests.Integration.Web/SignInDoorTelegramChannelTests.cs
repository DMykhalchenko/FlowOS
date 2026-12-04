// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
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
/// #5292 / DEC-122 ruling 5 — the phone door delivers its code through the platform bot when the number
/// already keys an account with an active <c>PlatformTelegramBinding</c>, and buys an SMS only when it
/// does not.
/// </summary>
/// <remarks>
/// Every test here is paired with its control, because the interesting assertions are all about an
/// ABSENCE — no SMS was bought — and an absence passes for every reason it could occur, including a door
/// that sent nothing at all. So «no SMS» is never asserted without «and the code went somewhere else» in
/// the same test, and the no-binding case is run through the identical request shape to prove the SMS
/// path still works and is what the binding actually diverted.
/// </remarks>
public sealed class SignInDoorTelegramChannelTests : IClassFixture<SignInDoorChannelWebFactory>
{
    private const string DoorSend = "/account/sign-in/phone";
    private const string DoorConfirm = "/account/sign-in/phone/confirm";

    private readonly SignInDoorChannelWebFactory _factory;

    public SignInDoorTelegramChannelTests(SignInDoorChannelWebFactory factory)
    {
        _factory = factory;
        _factory.Sms.Sent.Clear();
        _factory.Sms.IsConfigured = true;
        _factory.Bot.Sent.Clear();
        _factory.Bot.FailSends = false;
        _factory.Bot.IsConfigured = true;
    }

    // The behaviour the task exists for.
    [Fact]
    public async Task ANumberWhoseAccountHoldsAnActiveBinding_IsSentTheCodeByTelegram_AndNoSmsIsBought()
    {
        var key = AccountPhoneKey.Create("+380671234601");
        const long ChatId = 900_001;
        await CreateAccountAsync(key, telegramChatId: ChatId);

        using var client = NewClient();
        var response = await PostAsync(client, DoorSend, ("PhoneNumber", key.Value));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("phase=code", response.Headers.Location!.OriginalString);
        // #11915 — the address carries no personal data: the number rides the sealed cookie.
        Assert.DoesNotContain("phone=", response.Headers.Location!.OriginalString);
        Assert.DoesNotContain("380671234601", response.Headers.Location!.OriginalString);

        var message = Assert.Single(_factory.Bot.Sent, m => m.ChatId == ChatId);
        Assert.Matches(@"\d{6}", message.Text);
        Assert.Empty(_factory.Sms.Sent);
    }

    // The control that makes the test above mean something: the SAME door, the SAME request shape, an
    // account with no binding — the SMS path is untouched and still fires. Without this, a door that had
    // simply stopped sending anything would pass the assertion above.
    [Fact]
    public async Task ANumberWithNoBinding_StillBuysAnSms_AndNothingIsSentThroughTheBot()
    {
        var key = AccountPhoneKey.Create("+380671234602");
        await CreateAccountAsync(key, telegramChatId: null);

        using var client = NewClient();
        var response = await PostAsync(client, DoorSend, ("PhoneNumber", key.Value));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("phase=code", response.Headers.Location!.OriginalString);

        Assert.Contains(_factory.Sms.Sent, m => m.To == key.Value);
        Assert.Empty(_factory.Bot.Sent);
    }

    // A REVOKED binding is not a channel. `IsActive` is `ActivatedAtUtc is not null && RevokedAtUtc is
    // null`, and a lookup that read only the first half would send codes into a chat the person has
    // deliberately disconnected — silently, since the bot swallows its own failures. The account is
    // otherwise identical to the first test's, so the difference measured here is the revocation alone.
    [Fact]
    public async Task ARevokedBinding_IsNotAChannel_AndTheDoorFallsBackToSms()
    {
        var key = AccountPhoneKey.Create("+380671234603");
        await CreateAccountAsync(key, telegramChatId: 900_003, revoked: true);

        using var client = NewClient();
        await PostAsync(client, DoorSend, ("PhoneNumber", key.Value));

        Assert.Empty(_factory.Bot.Sent);
        Assert.Contains(_factory.Sms.Sent, m => m.To == key.Value);
    }

    // The `botConfigured` guard, which would otherwise be the one line in this change with no test that
    // fails without it — the exact gap this same review found in #5297 and asked to be closed there.
    // An unconfigured bot is "no Telegram channel exists here", NOT a channel that silently drops the
    // code: `PlatformTelegramBotSender.SendAsync` returns without sending when there is no token, so a
    // door that skipped this check would answer "we sent a code" while nothing went anywhere — the
    // shape of the #5284 outage. The capturing fake asserts it is never called in this state, so this
    // also proves the door does not merely recover afterwards but never asks in the first place.
    [Fact]
    public async Task WithAnUnconfiguredBot_ABoundNumberIsTreatedAsHavingNoChannel_AndGetsAnSms()
    {
        var key = AccountPhoneKey.Create("+380671234610");
        await CreateAccountAsync(key, telegramChatId: 900_010);
        _factory.Bot.IsConfigured = false;

        using var client = NewClient();
        var response = await PostAsync(client, DoorSend, ("PhoneNumber", key.Value));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("phase=code", response.Headers.Location!.OriginalString);

        Assert.Empty(_factory.Bot.Sent);
        Assert.Contains(_factory.Sms.Sent, m => m.To == key.Value);
    }

    // Anti-enumeration, and the constraint that shapes the whole change (#5249). The channel is chosen
    // from a fact about the account — whether it has Telegram — so if the choice were visible the door
    // would answer TWO questions it must not: whether the number is registered, and whether that person
    // uses Telegram. This asserts the three answers are the same answer.
    [Fact]
    public async Task TheDoorAnswersIdentically_WithABinding_WithoutOne_AndForANumberNobodyRegistered()
    {
        var bound = AccountPhoneKey.Create("+380671234604");
        var unbound = AccountPhoneKey.Create("+380671234605");
        var unknown = AccountPhoneKey.Create("+380679999601");
        await CreateAccountAsync(bound, telegramChatId: 900_004);
        await CreateAccountAsync(unbound, telegramChatId: null);

        using var client = NewClient();
        var boundResponse = await PostAsync(client, DoorSend, ("PhoneNumber", bound.Value));
        var unboundResponse = await PostAsync(client, DoorSend, ("PhoneNumber", unbound.Value));
        var unknownResponse = await PostAsync(client, DoorSend, ("PhoneNumber", unknown.Value));

        Assert.Equal(boundResponse.StatusCode, unboundResponse.StatusCode);
        Assert.Equal(boundResponse.StatusCode, unknownResponse.StatusCode);

        // Compared with the echoed number removed: it is the caller's own input, so it is not a signal,
        // and leaving it in would make three identical answers look different.
        var boundLocation = WithoutPhone(boundResponse.Headers.Location!.OriginalString);
        Assert.Equal(boundLocation, WithoutPhone(unboundResponse.Headers.Location!.OriginalString));
        Assert.Equal(boundLocation, WithoutPhone(unknownResponse.Headers.Location!.OriginalString));

        // And the half a redirect cannot show: the answers being equal is not the channel being equal.
        // This is the premise the assertions above are worth anything under — if all three had taken the
        // same channel, "indistinguishable" would be true for a reason this change did not cause.
        //
        // The unknown number DOES get an SMS here, and that is not a leak — it is the difference between
        // this door and recovery. Recovery sends nothing to a number it cannot find, because there is
        // nothing to recover; this door is a REGISTRATION door as well (DEC-121: it does not know which
        // until step two), so an unknown number is a person signing up and the code is what they need.
        Assert.Single(_factory.Bot.Sent, m => m.ChatId == 900_004);
        Assert.Equal(
            [unbound.Value, unknown.Value],
            _factory.Sms.Sent.Select(m => m.To).Order().ToArray());
        Assert.DoesNotContain(_factory.Sms.Sent, m => m.To == bound.Value);
    }

    // Found in review of #5292, and the sharpest test in this file. The three answers above are equal
    // only while SMS is HEALTHY; the leak lives in the failure. On a stand with a working bot and no
    // TurboSMS credential — which is every stand today (#5284) — the first version of this change
    // answered `phase=code` to a number with Telegram and `?error=` to every other number, because only
    // the SMS branch could fail visibly. That is a working unauthenticated oracle for both facts the
    // design forbids leaking, and no test with an always-succeeding SMS sender can see it.
    [Fact]
    public async Task WithNoSmsProviderButAWorkingBot_TheDoorStillAnswersIdenticallyForEveryNumber()
    {
        var bound = AccountPhoneKey.Create("+380671234607");
        var unbound = AccountPhoneKey.Create("+380671234608");
        var unknown = AccountPhoneKey.Create("+380679999602");
        await CreateAccountAsync(bound, telegramChatId: 900_007);
        await CreateAccountAsync(unbound, telegramChatId: null);

        _factory.Sms.IsConfigured = false;

        using var client = NewClient();
        var boundResponse = await PostAsync(client, DoorSend, ("PhoneNumber", bound.Value));
        var unboundResponse = await PostAsync(client, DoorSend, ("PhoneNumber", unbound.Value));
        var unknownResponse = await PostAsync(client, DoorSend, ("PhoneNumber", unknown.Value));

        var boundLocation = WithoutPhone(boundResponse.Headers.Location!.OriginalString);
        Assert.Equal(boundLocation, WithoutPhone(unboundResponse.Headers.Location!.OriginalString));
        Assert.Equal(boundLocation, WithoutPhone(unknownResponse.Headers.Location!.OriginalString));
        Assert.DoesNotContain("error=", boundLocation);

        // The premise: the SMS branch really was taken and really did refuse for two of the three, so the
        // equality above is three answers to three different fates, not three identical no-ops.
        Assert.Empty(_factory.Sms.Sent);
        Assert.Single(_factory.Bot.Sent);
    }

    // #5416 — the truly-empty case, distinct from the test above. There, a bound number really CAN
    // still succeed while SMS is down, so the silence protects a real answer that varies by number.
    // Here neither channel exists at all: `ResolveActiveTelegramChatIdAsync` returns null for every
    // number once the bot itself is unconfigured (it never even queries bindings), so a bound number
    // and an unbound one land in the identical SMS branch and get the identical refusal. That
    // uniformity is what DEC-122 ruling 7's closing note says is safe to say out loud — "no channel
    // configured on this stand at all" is a fact about the STAND, not about any number — and this
    // asserts the door already does, via the `!botConfigured` branch `HandlePhoneDoorSend` has carried
    // since #5278. What was missing was this test: on prod (12 of 13 accounts, no binding, SMS
    // unconfigured until flowos-ops#1958) the code path exercised here was never proven to answer with
    // `otp_unavailable` rather than a `phase=code` screen with nothing behind it.
    [Fact]
    public async Task WithNeitherChannelConfigured_TheDoorSaysSoInsteadOfPresentingACodeScreen_ForEveryNumber()
    {
        var bound = AccountPhoneKey.Create("+380671234611");
        var unbound = AccountPhoneKey.Create("+380671234612");
        await CreateAccountAsync(bound, telegramChatId: 900_011);
        await CreateAccountAsync(unbound, telegramChatId: null);

        _factory.Bot.IsConfigured = false;
        _factory.Sms.IsConfigured = false;

        using var client = NewClient();
        var boundResponse = await PostAsync(client, DoorSend, ("PhoneNumber", bound.Value));
        var unboundResponse = await PostAsync(client, DoorSend, ("PhoneNumber", unbound.Value));

        foreach (var response in new[] { boundResponse, unboundResponse })
        {
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.DoesNotContain("phase=code", response.Headers.Location!.OriginalString);
            Assert.Contains("error=otp_unavailable", response.Headers.Location!.OriginalString);
        }

        Assert.Empty(_factory.Bot.Sent);
        Assert.Empty(_factory.Sms.Sent);
    }

    // The other half of the same rule: a chat the bot can no longer reach (blocked, or the Telegram
    // account deleted) must not be visible — but is no longer a dead end. This pinned the OLD ruling
    // (no fallback at all) until #5300/DEC-122 ruling 6: the owner settled that ruling 3's prohibition is
    // on reacting to a failure the server cannot SEE, and a bot that reports `false` is exactly the
    // failure it CAN see, so it now falls back to SMS — deliberately updated, per that ruling's own DoD,
    // rather than left to silently drift.
    [Fact]
    public async Task ABoundChatTheBotCannotReach_FallsBackToSms_AndStaysInvisible()
    {
        var bound = AccountPhoneKey.Create("+380671234609");
        var unknown = AccountPhoneKey.Create("+380679999603");
        await CreateAccountAsync(bound, telegramChatId: 900_009);

        _factory.Bot.FailSends = true;

        // Two clients, not one — the pending-registration cookie DoorSend writes is per-browser, and a
        // shared client's second send would overwrite the first's before its own confirm ever ran.
        using var boundClient = NewClient();
        using var unknownClient = NewClient();
        var boundResponse = await PostAsync(boundClient, DoorSend, ("PhoneNumber", bound.Value));
        var unknownResponse = await PostAsync(unknownClient, DoorSend, ("PhoneNumber", unknown.Value));

        Assert.Equal(
            WithoutPhone(unknownResponse.Headers.Location!.OriginalString),
            WithoutPhone(boundResponse.Headers.Location!.OriginalString));

        // Now bought for BOTH numbers — the one whose Telegram send failed, and the one that never had a
        // binding at all. Which reason produced the SMS stays invisible from outside (the redirects above
        // are identical); this is the internal check that the fallback really fired.
        Assert.Contains(_factory.Sms.Sent, m => m.To == bound.Value);
        Assert.Contains(_factory.Sms.Sent, m => m.To == unknown.Value);

        // #5299's fix, reused: the SMS carries the code Telegram already minted, not a second one. The
        // confirm step accepting it is what proves that — a fresh, un-issued code would be refused.
        var boundCode = SoleCodeMatching(_factory.Sms.Sent, m => m.To == bound.Value);
        var confirm = await PostAsync(boundClient, DoorConfirm, ("Code", boundCode));
        Assert.DoesNotContain("error=", confirm.Headers.Location!.OriginalString);
    }

    // DoD: the confirm step has no channel branch of its own. The code the bot delivered is verified by
    // the same `VerifyPhoneVerificationCodeHandler` an SMS code goes through, and signs the person in.
    [Fact]
    public async Task ACodeDeliveredByTelegram_VerifiesThroughTheOrdinaryConfirmStep_AndSignsThePersonIn()
    {
        var key = AccountPhoneKey.Create("+380671234606");
        const long ChatId = 900_006;
        await CreateAccountAsync(key, telegramChatId: ChatId);

        using var client = NewClient();
        await PostAsync(client, DoorSend, ("PhoneNumber", key.Value));

        var code = SoleCodeSentToChat(ChatId);
        var confirm = await PostAsync(client, DoorConfirm, ("Code", code));

        Assert.Equal(HttpStatusCode.Redirect, confirm.StatusCode);
        Assert.DoesNotContain("error=", confirm.Headers.Location!.OriginalString);
        Assert.Contains(confirm.Headers.GetValues("Set-Cookie"),
            cookie => cookie.StartsWith(".AspNetCore.Identity.Application", StringComparison.Ordinal));
    }

    private static string WithoutPhone(string location) =>
        Regex.Replace(location, @"[?&]phone=[^&]*", string.Empty);

    private string SoleCodeSentToChat(long chatId)
    {
        var message = Assert.Single(_factory.Bot.Sent, m => m.ChatId == chatId);
        var match = Regex.Match(message.Text, @"\d{6}");
        Assert.True(match.Success, $"No code found in the bot message: {message.Text}");
        return match.Value;
    }

    private static string SoleCodeMatching(IEnumerable<SmsMessage> sent, Func<SmsMessage, bool> predicate)
    {
        var message = Assert.Single(sent, m => predicate(m));
        var match = Regex.Match(message.Text, @"\d{6}");
        Assert.True(match.Success, $"No code found in the SMS message: {message.Text}");
        return match.Value;
    }

    /// Each test arrives from its own address — the door is IP-partitioned (5 sends per 15 minutes,
    /// because each permit used to be an SMS FlowOS pays for), and a suite sharing one caller would burn
    /// that budget and start measuring the rate limiter instead of the door.
    private HttpClient NewClient()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("CF-Connecting-IP", $"203.0.114.{Interlocked.Increment(ref _callerSeed) % 250 + 1}");
        return client;
    }

    private static int _callerSeed;

    private static Task<HttpResponseMessage> PostAsync(
        HttpClient client, string path, params (string Key, string Value)[] fields) =>
        client.PostAsync(path, new FormUrlEncodedContent(
            fields.Select(f => new KeyValuePair<string, string>(f.Key, f.Value))));

    /// The shape `TelegramSignInRegistration` produces: an account keyed on the number, with no password
    /// and no email, and — when <paramref name="telegramChatId"/> is given — the binding that was issued
    /// in the same operation that created it.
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

/// <summary>
/// The recovery suite's factory plus the two things this one needs: the Telegram module's own context in
/// memory, and a capturing platform-bot sender. The platform bot is also CONFIGURED here, deliberately —
/// the door treats an unconfigured bot as "no Telegram channel exists", so a factory that left it off
/// would send every test down the SMS path and the whole suite would pass without ever exercising the
/// change.
/// </summary>
public sealed class SignInDoorChannelWebFactory : WebApplicationFactory<Program>
{
    private readonly string _dbSeed = "signin-channel-" + Guid.NewGuid().ToString("N");

    public SwitchableSmsSender Sms { get; } = new();
    public CapturingPlatformTelegramBotSender Bot { get; } = new();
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
            var inMemoryProvider = new ServiceCollection()
                .AddEntityFrameworkInMemoryDatabase()
                .BuildServiceProvider();

            SwapForInMemory<PlatformDbContext>(services, inMemoryProvider, _dbSeed);
            SwapForInMemory<RelationshipsDbContext>(services, inMemoryProvider, _dbSeed);
            // TelegramDbContext is not swapped for an in-memory one. That started as a workaround —
            // its `EnabledCommands` mapping composed a converter onto a Postgres `text[]` column and the
            // InMemory provider's element convention could not build the model at all, taking every test
            // in the host down with it (flowos-ops#1907, hit on #5290's branch and again here) — and
            // #5296 has since fixed that, so it is no longer a limitation. It stays because it is the
            // right LEVEL, not because the other option is unavailable: what this suite asserts is the
            // door's channel CHOICE, which reads bindings through this port and nothing lower, so a fake
            // here keeps the test measuring the decision rather than the Telegram module's mapping.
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

/// Records what the platform bot would have said, and to which chat.
public sealed class CapturingPlatformTelegramBotSender : IPlatformTelegramBotSender
{
    public List<(long ChatId, string Text)> Sent { get; } = [];

    /// A chat the bot can no longer reach — the person blocked it, or deleted that Telegram account.
    /// The real sender swallows the Telegram error and returns false; nothing throws.
    public bool FailSends { get; set; }

    /// #5297 put this on the sender, and #5292's door reads it there rather than from options — so the
    /// suite must be able to turn it off, and the door must never reach a send without asking.
    public bool IsConfigured { get; set; } = true;

    public Task<bool> SendAsync(long chatId, string text, CancellationToken cancellationToken)
    {
        Assert.True(IsConfigured, "The door must check IsConfigured before ever calling SendAsync (#5292/#5297).");

        if (FailSends)
            return Task.FromResult(false);

        Sent.Add((chatId, text));
        return Task.FromResult(true);
    }

    /// DEC-432 — the contact requests alone, so a test can assert the bot never asked for a phone.
    public List<long> ContactRequests { get; } = [];

    public Task<bool> SendRequestContactAsync(long chatId, string text, CancellationToken cancellationToken)
    {
        if (FailSends)
            return Task.FromResult(false);

        ContactRequests.Add(chatId);
        Sent.Add((chatId, text));
        return Task.FromResult(true);
    }
}

/// The binding store, at the port rather than the database — see the comment in the factory
/// (flowos-ops#1907). Deliberately NOT a stub that answers a fixed value: it holds real
/// <see cref="PlatformTelegramBinding"/> aggregates and applies the aggregate's own <c>IsActive</c>, so
/// the revoked-binding test measures the domain rule and not a flag the test itself set.
public sealed class InMemoryPlatformTelegramBindingRepository : IPlatformTelegramBindingRepository
{
    private readonly List<PlatformTelegramBinding> _bindings = [];

    public Task AddAsync(PlatformTelegramBinding binding, CancellationToken cancellationToken)
    {
        _bindings.Add(binding);
        return Task.CompletedTask;
    }

    public Task<PlatformTelegramBinding?> FindByCodeAsync(string code, CancellationToken cancellationToken) =>
        Task.FromResult(_bindings.FirstOrDefault(b => b.Code == code));

    public Task<PlatformTelegramBinding?> FindActiveByTelegramUserIdAsync(
        long telegramUserId, CancellationToken cancellationToken) =>
        Task.FromResult(_bindings
            .Where(b => b.TelegramUserId == telegramUserId && b.IsActive)
            .OrderByDescending(b => b.ActivatedAtUtc)
            .FirstOrDefault());

    public Task<IReadOnlyList<PlatformTelegramBinding>> ListActiveByActorAsync(
        PlatformActorId actorId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PlatformTelegramBinding>>(
            _bindings
                .Where(b => b.ActorId == actorId && b.IsActive)
                .OrderByDescending(b => b.ActivatedAtUtc)
                .ToList());

    public Task<bool> HasActiveBindingAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
        Task.FromResult(_bindings.Any(b => b.ActorId == actorId && b.IsActive));

    /// Review of #12176 — a store that fails to save, so a test can reach the half-made birth the registration must undo.
    public bool FailSaves { get; set; }

    public Task SaveChangesAsync(CancellationToken cancellationToken) =>
        FailSaves ? throw new InvalidOperationException("test.binding_save_failed") : Task.CompletedTask;
}

/// Like <c>CapturingSmsSender</c>, but able to say it is NOT configured — the state every stand is
/// actually in (#5284: no TurboSMS credential has ever been filed), and the one the enumeration test
/// below needs. A capturing sender that always succeeds cannot reach the branch where the two channels
/// answer differently, which is exactly how the leak this suite now covers got written.
public sealed class SwitchableSmsSender : ISmsSender
{
    public List<SmsMessage> Sent { get; } = [];

    public bool IsConfigured { get; set; } = true;

    public Task<bool> SendAsync(SmsMessage message, CancellationToken cancellationToken)
    {
        Sent.Add(message);
        return Task.FromResult(true);
    }
}
