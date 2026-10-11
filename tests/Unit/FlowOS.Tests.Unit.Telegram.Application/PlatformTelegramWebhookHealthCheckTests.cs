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
    private const string Token = "abc123";
    private const string ExpectedUrl = "https://flowos.in.ua/telegram/platform-webhook/" + Token;
    // #7271 — what a description may say: the address with its last segment, the webhook token, masked.
    private const string RedactedUrl = "https://flowos.in.ua/telegram/platform-webhook/***";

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
        => CheckSeeingAt(Now, pending, lastErrorUtc);

    private PlatformTelegramWebhookHealthCheck CheckSeeingAt(DateTimeOffset now, int pending, DateTime? lastErrorUtc)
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
        return BuildCheck(_ => botClient, ClockAt(now));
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
        Assert.Contains(RedactedUrl, result.Description);
        Assert.DoesNotContain(Token, result.Description);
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
        Assert.Contains(RedactedUrl, result.Description);
        Assert.DoesNotContain(Token, result.Description);
        Assert.Contains("staging.flowos.in.ua", result.Description);
    }

    // #7271 — the same stand and route under another token: with both tokens masked the two addresses read
    // alike, so the description has to say that the token is what differs — and still print neither.
    [Fact]
    public async Task Returns_Degraded_naming_the_token_when_only_the_token_differs_and_prints_neither()
    {
        var botClient = Substitute.For<ITelegramBotClient>();
        botClient.SendRequest<WebhookInfo>(Arg.Any<IRequest<WebhookInfo>>(), Arg.Any<CancellationToken>())
            .Returns(new WebhookInfo { Url = "https://flowos.in.ua/telegram/platform-webhook/old-token-777" });

        var check = BuildCheck(_ => botClient);

        var result = await check.CheckAsync(BotToken, ExpectedUrl, default);

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.Contains("different token", result.Description);
        Assert.DoesNotContain(Token, result.Description);
        Assert.DoesNotContain("old-token-777", result.Description);
    }

    [Theory]
    [InlineData("https://flowos.in.ua/telegram/platform-webhook/abc123", "https://flowos.in.ua/telegram/platform-webhook/***")]
    [InlineData("https://flowos.in.ua/telegram/platform-webhook/abc123/", "https://flowos.in.ua/telegram/platform-webhook/***")]
    [InlineData("https://flowos.in.ua/hook?secret=abc123", "https://flowos.in.ua/***")]
    [InlineData("https://flowos.in.ua", "https://flowos.in.ua")]
    [InlineData("not an address abc123", "<unreadable address>")]
    public void Redact_keeps_the_stand_and_the_route_and_drops_the_last_segment(string url, string expected) =>
        Assert.Equal(expected, PlatformTelegramWebhookHealthCheck.Redact(url));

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
        Assert.Contains(RedactedUrl, result.Description);
        Assert.DoesNotContain(Token, result.Description);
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

    /// #5430 — a stall that outlives RecentErrorWindow makes the most recent sample's error look stale
    /// even though the queue never drained; only remembering "pending since" across polls still catches
    /// this. Reproduces the exact gap the previous control test (`_older_than_the_window`) codified.
    [Fact]
    public async Task Returns_Degraded_when_the_queue_has_stayed_pending_longer_than_the_window_even_with_a_stale_error()
    {
        var staleError = Now.AddMinutes(-1).UtcDateTime;

        var firstPoll = CheckSeeingAt(Now, pending: 3, lastErrorUtc: staleError);
        var firstResult = await firstPoll.CheckAsync(BotToken, ExpectedUrl, default);
        Assert.Equal(HealthStatus.Degraded, firstResult.Status);

        // Force a fresh API poll, as would naturally happen once the 60s throttle cache expires.
        _cache.Remove(PlatformTelegramWebhookHealthCheck.CacheKey);

        var laterNow = Now.Add(PlatformTelegramWebhookHealthCheck.RecentErrorWindow).AddMinutes(1);
        var secondPoll = CheckSeeingAt(laterNow, pending: 3, lastErrorUtc: staleError);
        var secondResult = await secondPoll.CheckAsync(BotToken, ExpectedUrl, default);

        Assert.Equal(HealthStatus.Degraded, secondResult.Status);
        Assert.Contains("stalled", secondResult.Description, StringComparison.OrdinalIgnoreCase);
    }

    /// CONTROL for the slow signal above: the queue draining and refilling must not accumulate a false
    /// "pending since" from a stall that already ended.
    [Fact]
    public async Task Returns_Healthy_when_the_queue_drained_before_the_window_elapsed_even_after_a_new_backlog_starts()
    {
        var firstPoll = CheckSeeingAt(Now, pending: 3, lastErrorUtc: Now.AddMinutes(-1).UtcDateTime);
        await firstPoll.CheckAsync(BotToken, ExpectedUrl, default);
        _cache.Remove(PlatformTelegramWebhookHealthCheck.CacheKey);

        // Queue drains before the window elapses — clears the "pending since" mark.
        var drainedAt = Now.AddMinutes(1);
        var drainPoll = CheckSeeingAt(drainedAt, pending: 0, lastErrorUtc: null);
        await drainPoll.CheckAsync(BotToken, ExpectedUrl, default);
        _cache.Remove(PlatformTelegramWebhookHealthCheck.CacheKey);

        // A new backlog starts; on its own this is ordinary traffic, not a resumption of the old stall.
        var laterNow = drainedAt.Add(PlatformTelegramWebhookHealthCheck.RecentErrorWindow).AddMinutes(1);
        var secondPoll = CheckSeeingAt(laterNow, pending: 2, lastErrorUtc: null);
        var secondResult = await secondPoll.CheckAsync(BotToken, ExpectedUrl, default);

        Assert.Equal(HealthStatus.Healthy, secondResult.Status);
    }

    /// #5430 — `LastErrorDate` is a bare `DateTime`; the comparison must not depend on its `Kind` being
    /// `Utc`, since a serializer change could hand back `Local` and the try/catch above does not cover
    /// this comparison.
    [Fact]
    public async Task Returns_Degraded_without_throwing_when_the_last_error_date_has_local_kind()
    {
        var localError = DateTime.SpecifyKind(Now.AddMinutes(-2).UtcDateTime, DateTimeKind.Local);
        var check = CheckSeeing(pending: 1, lastErrorUtc: localError);

        var result = await check.CheckAsync(BotToken, ExpectedUrl, default);

        Assert.Equal(HealthStatus.Degraded, result.Status);
    }
}
