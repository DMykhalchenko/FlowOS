// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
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
/// #6214 — the phone-verification step for the unauthenticated booking form (#6211):
/// <c>/public/book/phone-otp/send</c> and <c>/verify</c>. Reuses <see cref="CapturingSmsSender"/>,
/// <see cref="CapturingTelegramBotSender"/> and <see cref="FakePlatformTelegramBindingRepository"/>
/// (defined in <c>PhoneRecoveryDoorTests.cs</c>) rather than redefining them — same doubles, a different
/// door and a different purpose.
/// </summary>
public sealed class BookingPhoneOtpDoorTests : IClassFixture<BookingPhoneOtpWebFactory>
{
    private readonly BookingPhoneOtpWebFactory _factory;

    public BookingPhoneOtpDoorTests(BookingPhoneOtpWebFactory factory)
    {
        _factory = factory;
        _factory.Sms.Sent.Clear();
        _factory.Telegram.Sent.Clear();
        _factory.Telegram.FailSends = false;
        _factory.Telegram.IsConfigured = true;
        _factory.TelegramBindings.Bindings.Clear();
    }

    // The dominant case: a brand-new visitor with no account and no Telegram binding gets an SMS.
    [Fact]
    public async Task ABrandNewVisitor_WithNoAccountAndNoBinding_IsVerifiedByAnSmsCode()
    {
        var key = AccountPhoneKey.Create("+380671235001");
        using var client = NewClient();

        var sendResponse = await client.PostAsJsonAsync("/public/book/phone-otp/send", new { PhoneNumber = key.Value });
        Assert.Equal(HttpStatusCode.OK, sendResponse.StatusCode);

        Assert.Empty(_factory.Telegram.Sent);
        var code = SoleCodeSentTo(key);

        var verifyResponse = await client.PostAsJsonAsync(
            "/public/book/phone-otp/verify", new { PhoneNumber = key.Value, Code = code });

        Assert.Equal(HttpStatusCode.OK, verifyResponse.StatusCode);
    }

    // The Telegram-first case: a RETURNING visitor whose number already keys an account with an active
    // binding is verified for free, with no SMS spent.
    [Fact]
    public async Task AReturningVisitor_WithAnActiveTelegramBinding_IsVerifiedViaTelegram_WithoutAnSmsBeingSent()
    {
        var key = AccountPhoneKey.Create("+380671235002");
        var chatId = await CreateAccountWithActiveBindingAsync(key);

        using var client = NewClient();
        var sendResponse = await client.PostAsJsonAsync("/public/book/phone-otp/send", new { PhoneNumber = key.Value });
        Assert.Equal(HttpStatusCode.OK, sendResponse.StatusCode);

        Assert.Empty(_factory.Sms.Sent);
        var message = Assert.Single(_factory.Telegram.Sent, m => m.ChatId == chatId);
        var code = Regex.Match(message.Text, @"\d{6}");
        Assert.True(code.Success, $"No code found in the Telegram message: {message.Text}");

        var verifyResponse = await client.PostAsJsonAsync(
            "/public/book/phone-otp/verify", new { PhoneNumber = key.Value, Code = code.Value });

        Assert.Equal(HttpStatusCode.OK, verifyResponse.StatusCode);
    }

    // The Telegram-unavailable fallback: a binding exists, but the platform bot has no token — the
    // dominant real-world shape of "Telegram doesn't work" (#5297) — so the door goes straight to SMS
    // without ever issuing a Telegram code.
    [Fact]
    public async Task WhenTheTelegramBotIsUnconfigured_TheDoorGoesStraightToSms_WithoutIssuingATelegramCode()
    {
        var key = AccountPhoneKey.Create("+380671235003");
        await CreateAccountWithActiveBindingAsync(key);
        _factory.Telegram.IsConfigured = false;

        using var client = NewClient();
        var sendResponse = await client.PostAsJsonAsync("/public/book/phone-otp/send", new { PhoneNumber = key.Value });
        Assert.Equal(HttpStatusCode.OK, sendResponse.StatusCode);

        Assert.Empty(_factory.Telegram.Sent);
        var code = SoleCodeSentTo(key);

        var verifyResponse = await client.PostAsJsonAsync(
            "/public/book/phone-otp/verify", new { PhoneNumber = key.Value, Code = code });

        Assert.Equal(HttpStatusCode.OK, verifyResponse.StatusCode);
    }

    // The Telegram-unavailable fallback's other shape: a binding exists and the bot HAS a token, but the
    // send itself fails (blocked, chat gone, transient API error). The door falls back to SMS carrying
    // the SAME code Telegram already minted — never a second one (#5299's rule, reused here).
    [Fact]
    public async Task WhenTheTelegramSendFails_TheSmsCarriesTheCodeAlreadyIssued_AndNoSecondCodeIsMinted()
    {
        var key = AccountPhoneKey.Create("+380671235004");
        await CreateAccountWithActiveBindingAsync(key);
        _factory.Telegram.FailSends = true;

        using var client = NewClient();
        var sendResponse = await client.PostAsJsonAsync("/public/book/phone-otp/send", new { PhoneNumber = key.Value });
        Assert.Equal(HttpStatusCode.OK, sendResponse.StatusCode);

        Assert.Empty(_factory.Telegram.Sent);
        var stored = Assert.Single(StoredCodesFor(key));
        var texted = SoleCodeSentTo(key);
        Assert.Equal(stored.Code, texted);

        var verifyResponse = await client.PostAsJsonAsync(
            "/public/book/phone-otp/verify", new { PhoneNumber = key.Value, Code = texted });

        Assert.Equal(HttpStatusCode.OK, verifyResponse.StatusCode);
    }

    [Fact]
    public async Task AWrongCode_IsRefused()
    {
        var key = AccountPhoneKey.Create("+380671235005");
        using var client = NewClient();
        await client.PostAsJsonAsync("/public/book/phone-otp/send", new { PhoneNumber = key.Value });
        SoleCodeSentTo(key);

        var verifyResponse = await client.PostAsJsonAsync(
            "/public/book/phone-otp/verify", new { PhoneNumber = key.Value, Code = "000000" });

        Assert.Equal(HttpStatusCode.BadRequest, verifyResponse.StatusCode);
        var body = await verifyResponse.Content.ReadFromJsonAsync<PhoneOtpErrorBody>();
        Assert.Equal("auth.phone_otp_incorrect", body?.Error);
        Assert.Equal(2, body?.AttemptsLeft);
    }

    // #7496/DEC-282 items 3–4 — three wrong codes lock the code, each answer says how many are left, and a second send
    // before 60 seconds is refused by the server with the seconds left (the per-IP window alone allowed five in ten minutes).
    [Fact]
    public async Task TheThirdWrongCode_LocksIt_AndEachAnswerCarriesTheAttemptsLeft()
    {
        var key = AccountPhoneKey.Create("+380671235031");
        using var client = NewClient();
        await client.PostAsJsonAsync("/public/book/phone-otp/send", new { PhoneNumber = key.Value });
        var code = SoleCodeSentTo(key);

        var left = new List<int?>();
        for (var i = 0; i < 3; i++)
        {
            var wrong = await client.PostAsJsonAsync("/public/book/phone-otp/verify", new { PhoneNumber = key.Value, Code = "000000" });
            Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
            left.Add((await wrong.Content.ReadFromJsonAsync<PhoneOtpErrorBody>())?.AttemptsLeft);
        }

        Assert.Equal([2, 1, 0], left);

        var locked = await client.PostAsJsonAsync("/public/book/phone-otp/verify", new { PhoneNumber = key.Value, Code = code });
        Assert.Equal(HttpStatusCode.BadRequest, locked.StatusCode);
        Assert.Equal("auth.phone_otp_attempts_exceeded", (await locked.Content.ReadFromJsonAsync<PhoneOtpErrorBody>())?.Error);
    }

    [Fact]
    public async Task AResendBeforeSixtySeconds_IsRefused_WithTheSecondsLeft_AndNothingIsSent()
    {
        var key = AccountPhoneKey.Create("+380671235032");
        using var client = NewClient();
        var first = await client.PostAsJsonAsync("/public/book/phone-otp/send", new { PhoneNumber = key.Value });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        SoleCodeSentTo(key);

        var second = await client.PostAsJsonAsync("/public/book/phone-otp/send", new { PhoneNumber = key.Value });

        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
        var body = await second.Content.ReadFromJsonAsync<PhoneOtpErrorBody>();
        Assert.Equal("auth.phone_otp_resend_too_soon", body?.Error);
        Assert.InRange(body?.RetryAfterSeconds ?? 0, 1, 60);
        SoleCodeSentTo(key);
    }

    [Fact]
    public async Task AMalformedNumber_IsRefused_AndNothingIsSent()
    {
        using var client = NewClient();

        var response = await client.PostAsJsonAsync("/public/book/phone-otp/send", new { PhoneNumber = "not-a-number" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(_factory.Sms.Sent);
        Assert.Empty(_factory.Telegram.Sent);
    }

    // The purpose scoping this task's own enum comment exists to prove out end to end: a code this door
    // issues is stored under PhoneOtpPurpose.UnauthenticatedBooking, not PhoneOwnership.
    [Fact]
    public async Task ACodeIssuedByThisDoor_IsStoredUnderTheUnauthenticatedBookingPurpose()
    {
        var key = AccountPhoneKey.Create("+380671235006");
        using var client = NewClient();
        await client.PostAsJsonAsync("/public/book/phone-otp/send", new { PhoneNumber = key.Value });

        var stored = Assert.Single(StoredCodesFor(key));
        Assert.Equal(PhoneOtpPurpose.UnauthenticatedBooking, stored.Purpose);
    }

    private IReadOnlyList<PhoneVerificationCode> StoredCodesFor(AccountPhoneKey key)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();

        return db.PhoneVerificationCodes.AsNoTracking().AsEnumerable()
            .Where(c => c.Phone.Value == key.Value)
            .ToList();
    }

    private string SoleCodeSentTo(AccountPhoneKey key)
    {
        var message = Assert.Single(_factory.Sms.Sent, m => m.To == key.Value);
        var match = Regex.Match(message.Text, @"\d{4,8}");
        Assert.True(match.Success, $"No code found in the message body: {message.Text}");
        return match.Value;
    }

    /// Same reasoning as <c>PhoneRecoveryDoorTests.NewClient</c>: the send door is IP-partitioned
    /// (5 per 10 minutes), so a whole suite sharing one address would 429 itself rather than test the
    /// door. Left ON deliberately, not switched off in config — the same protection production has.
    private HttpClient NewClient()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("CF-Connecting-IP", $"203.0.113.{Interlocked.Increment(ref _callerSeed) % 250 + 1}");
        return client;
    }

    private static int _callerSeed;

    private async Task<long> CreateAccountWithActiveBindingAsync(AccountPhoneKey key)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = FlowOSUser.CreatePlatformUser(key);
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

internal sealed record PhoneOtpErrorBody(string Error, int? AttemptsLeft = null, int? RetryAfterSeconds = null);

/// <summary>
/// Mirrors <c>PhoneRecoveryWebFactory</c>'s substitutions but with no <c>IDeferredWork</c> swap: unlike
/// the recovery door, this door's send runs on the request thread — there is no account-existence
/// question to protect the DURATION of (#5292's reticence does not apply to a purpose with no account
/// half the time), so there is nothing here to defer.
/// </summary>
public sealed class BookingPhoneOtpWebFactory : WebApplicationFactory<Program>
{
    private readonly string _platformDbName = "platform-booking-otp-" + Guid.NewGuid().ToString("N");

    public CapturingSmsSender Sms { get; } = new();
    public CapturingTelegramBotSender Telegram { get; } = new();
    public FakePlatformTelegramBindingRepository TelegramBindings { get; } = new();
    public CapturingEmailSender Email { get; } = new();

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
            var inMemoryProvider = new ServiceCollection()
                .AddEntityFrameworkInMemoryDatabase()
                .BuildServiceProvider();

            SwapForInMemory<PlatformDbContext>(services, inMemoryProvider, _platformDbName);

            services.RemoveAll<ISmsSender>();
            services.AddSingleton<ISmsSender>(Sms);

            // DEC-365 — see PhoneRecoveryWebFactory: unconfigured unless a test switches it on.
            services.RemoveAll<FlowOS.Modules.Notifications.Application.IEmailSender>();
            services.AddSingleton<FlowOS.Modules.Notifications.Application.IEmailSender>(Email);

            services.RemoveAll<IPlatformTelegramBotSender>();
            services.AddSingleton<IPlatformTelegramBotSender>(Telegram);

            // See PhoneRecoveryWebFactory's own comment on this same substitution — TelegramDbContext's
            // EnabledCommands column is real-Postgres-only, so this fake sidesteps the InMemory provider
            // throwing while building that model, same as it already does for the recovery door's tests.
            services.RemoveAll<IPlatformTelegramBindingRepository>();
            services.AddSingleton<IPlatformTelegramBindingRepository>(TelegramBindings);

            services.AddSingleton<IDataProtectionProvider, EphemeralDataProtectionProvider>();
        });
    }
}
