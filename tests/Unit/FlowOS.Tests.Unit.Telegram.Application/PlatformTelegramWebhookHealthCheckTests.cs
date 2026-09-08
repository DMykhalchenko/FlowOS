using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Infrastructure;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Telegram.Bot;
using Telegram.Bot.Requests.Abstractions;
using Telegram.Bot.Types;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

public sealed class PlatformTelegramWebhookHealthCheckTests : IDisposable
{
    private const string BotToken = "123:platform-bot";
    private const string ExpectedUrl = "https://flowos.in.ua/telegram/platform-webhook/abc123";

    private readonly IMemoryCache _cache = new MemoryCache(new MemoryCacheOptions());

    private PlatformTelegramWebhookHealthCheck BuildCheck(
        Func<string, ITelegramBotClient> factory, TimeProvider? clock = null)
        => new(null!, null!, _cache, NullLogger<PlatformTelegramWebhookHealthCheck>.Instance, factory, clock);

    // #5419 — a fixed "now" so a test about "recent" is not a test about the wall clock.
    private static readonly DateTimeOffset Now = new(2026, 9, 8, 20, 0, 0, TimeSpan.Zero);

    private static TimeProvider ClockAt(DateTimeOffset now)
    {
        var clock = Substitute.For<TimeProvider>();
        clock.GetUtcNow().Returns(now);
        return clock;
    }

    private PlatformTelegramWebhookHealthCheck CheckSeeing(int pending, DateTime? lastErrorUtc)
    {
        var botClient = Substitute.For<ITelegramBotClient>();
        botClient.SendRequest<WebhookInfo>(Arg.Any<IRequest<WebhookInfo>>(), Arg.Any<CancellationToken>())
            .Returns(new WebhookInfo
            {
                Url = ExpectedUrl,
                PendingUpdateCount = pending,
                LastErrorDate = lastErrorUtc,
                LastErrorMessage = lastErrorUtc is null ? null : "Wrong response from the webhook: 422 Unprocessable Entity",
            });
        return BuildCheck(_ => botClient, ClockAt(Now));
    }

    private static IConfiguration ConfigurationWithBaseUrl(string? baseUrl)
    {
        var configuration = new ConfigurationManager();
        if (baseUrl is not null)
            configuration["Telegram:WebhookBaseUrl"] = baseUrl;
        return configuration;
    }

    [Fact]
    public async Task Returns_Degraded_when_webhook_not_registered()
    {
        var botClient = Substitute.For<ITelegramBotClient>();
        botClient.SendRequest<WebhookInfo>(Arg.Any<IRequest<WebhookInfo>>(), Arg.Any<CancellationToken>())
            .Returns(new WebhookInfo { Url = string.Empty });

        var check = BuildCheck(_ => botClient);

        var result = await check.CheckAsync(BotToken, ExpectedUrl, default);

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.Contains(ExpectedUrl, result.Description);
    }

    [Fact]
    public async Task Returns_Degraded_when_registered_url_points_at_another_stand()
    {
        var botClient = Substitute.For<ITelegramBotClient>();
        botClient.SendRequest<WebhookInfo>(Arg.Any<IRequest<WebhookInfo>>(), Arg.Any<CancellationToken>())
            .Returns(new WebhookInfo { Url = "https://staging.flowos.in.ua/telegram/platform-webhook/abc123" });

        var check = BuildCheck(_ => botClient);

        var result = await check.CheckAsync(BotToken, ExpectedUrl, default);

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.Contains(ExpectedUrl, result.Description);
        Assert.Contains("staging.flowos.in.ua", result.Description);
    }

    [Fact]
    public async Task Returns_Healthy_when_registered_url_matches_expected()
    {
        var botClient = Substitute.For<ITelegramBotClient>();
        botClient.SendRequest<WebhookInfo>(Arg.Any<IRequest<WebhookInfo>>(), Arg.Any<CancellationToken>())
            .Returns(new WebhookInfo { Url = ExpectedUrl });

        var check = BuildCheck(_ => botClient);

        var result = await check.CheckAsync(BotToken, ExpectedUrl, default);

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    [Fact]
    public async Task Returns_Degraded_when_the_bot_api_call_fails()
    {
        var check = BuildCheck(_ => throw new InvalidOperationException("bot api unreachable"));

        var result = await check.CheckAsync(BotToken, ExpectedUrl, default);

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.Contains(ExpectedUrl, result.Description);
    }

    [Fact]
    public async Task CheckHealthAsync_Returns_Healthy_when_platform_bot_not_configured()
    {
        var options = Options.Create(new PlatformTelegramBotOptions());
        var check = new PlatformTelegramWebhookHealthCheck(
            options, ConfigurationWithBaseUrl(null), _cache, NullLogger<PlatformTelegramWebhookHealthCheck>.Instance,
            _ => throw new InvalidOperationException("should not be called"));

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    [Fact]
    public async Task CheckHealthAsync_Returns_Degraded_when_webhook_base_url_is_unset()
    {
        var options = Options.Create(new PlatformTelegramBotOptions
        {
            BotToken = BotToken,
            WebhookToken = "abc123",
            WebhookSecret = "secret",
            BotUsername = "flowos_bot",
        });
        var check = new PlatformTelegramWebhookHealthCheck(
            options, ConfigurationWithBaseUrl(null), _cache, NullLogger<PlatformTelegramWebhookHealthCheck>.Instance,
            _ => throw new InvalidOperationException("should not be called"));

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Degraded, result.Status);
    }

    [Fact]
    public async Task CheckHealthAsync_Returns_Healthy_when_registered_url_matches_expected()
    {
        var options = Options.Create(new PlatformTelegramBotOptions
        {
            BotToken = BotToken,
            WebhookToken = "abc123",
            WebhookSecret = "secret",
            BotUsername = "flowos_bot",
        });
        var botClient = Substitute.For<ITelegramBotClient>();
        botClient.SendRequest<WebhookInfo>(Arg.Any<IRequest<WebhookInfo>>(), Arg.Any<CancellationToken>())
            .Returns(new WebhookInfo { Url = ExpectedUrl });

        var check = new PlatformTelegramWebhookHealthCheck(
            options, ConfigurationWithBaseUrl("https://flowos.in.ua"), _cache,
            NullLogger<PlatformTelegramWebhookHealthCheck>.Instance, _ => botClient);

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    public void Dispose() => _cache.Dispose();

    /// #5419 — the state that took every Telegram door down while `/health/deep` said Healthy: the
    /// webhook is registered, points at us, and is not moving. Telegram redelivers in order, so the one
    /// stuck update holds back every later one, from everyone.
    [Fact]
    public async Task Returns_Degraded_when_the_queue_is_pending_and_erroring_now()
    {
        var check = CheckSeeing(pending: 1, lastErrorUtc: Now.AddMinutes(-2).UtcDateTime);

        var result = await check.CheckAsync(BotToken, ExpectedUrl, default);

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.Contains("stalled", result.Description, StringComparison.OrdinalIgnoreCase);
    }

    /// CONTROL. A backlog on its own is ordinary traffic — updates arrive and are worked through. If this
    /// went Degraded the check would cry wolf on every busy minute, and an alarm that fires on normal
    /// operation is worse than none: it is the one people learn to scroll past.
    [Fact]
    public async Task Returns_Healthy_when_updates_are_pending_but_nothing_is_failing()
    {
        var check = CheckSeeing(pending: 7, lastErrorUtc: null);

        var result = await check.CheckAsync(BotToken, ExpectedUrl, default);

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    /// CONTROL. An error that already cleared leaves an empty queue behind it. `last_error_date` is
    /// sticky — Telegram keeps reporting the last failure long after delivery recovered — so reading it
    /// alone would report a permanent fault from a single blip.
    [Fact]
    public async Task Returns_Healthy_when_an_error_is_recent_but_the_queue_has_drained()
    {
        var check = CheckSeeing(pending: 0, lastErrorUtc: Now.AddMinutes(-2).UtcDateTime);

        var result = await check.CheckAsync(BotToken, ExpectedUrl, default);

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    /// CONTROL. Pending plus an OLD error is a backlog being worked through, not a jam: a genuinely
    /// stuck queue produces a fresh error every minute or two, so the error stops being old.
    [Fact]
    public async Task Returns_Healthy_when_the_error_is_older_than_the_window()
    {
        var check = CheckSeeing(
            pending: 3,
            lastErrorUtc: Now.Add(-PlatformTelegramWebhookHealthCheck.RecentErrorWindow).AddMinutes(-1).UtcDateTime);

        var result = await check.CheckAsync(BotToken, ExpectedUrl, default);

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }
}
