using System.Diagnostics.Metrics;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Infrastructure.Releases;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Infrastructure;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Telegram.Bot;
using Telegram.Bot.Requests.Abstractions;
using Telegram.Bot.Types;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

/// #5430 — the worker is what makes the health check's Degraded result reach a Serilog Error line on a
/// clock of its own, since prod never polls `/health/deep`. These tests hold the worker to that mapping;
/// the check's own predicate logic is covered by <see cref="PlatformTelegramWebhookHealthCheckTests"/>.
/// <para>
/// Built through a real <see cref="HealthCheckService"/> (not a hand-constructed
/// <see cref="PlatformTelegramWebhookHealthCheck"/>) because that IS the production wiring: measured
/// directly that <c>AddCheck&lt;T&gt;</c> does not make T resolvable via plain <c>GetService&lt;T&gt;</c>,
/// only through the health-check pipeline (#5430).
/// </para>
public sealed class PlatformTelegramWebhookMonitorWorkerTests : IDisposable
{
    private readonly IMemoryCache _cache = new MemoryCache(new MemoryCacheOptions());
    private readonly WorkerHeartbeatRegistry _registry = new(TimeProvider.System, new DummyMeterFactory());

    private PlatformTelegramWebhookMonitorWorker BuildWorker(Func<string, ITelegramBotClient> botClientFactory, bool signInFlagOn = true)
    {
        var registration = new WorkerHeartbeatRegistration(
            typeof(PlatformTelegramWebhookMonitorWorker),
            "platform-telegram-webhook-monitor",
            PlatformTelegramWebhookMonitorWorker.MonitorInterval,
            WorkerHeartbeatServiceCollectionExtensions.StalenessThresholdFor(
                PlatformTelegramWebhookMonitorWorker.MonitorInterval,
                WorkerHeartbeatServiceCollectionExtensions.DefaultStalenessFactor));
        var heartbeat = new WorkerHeartbeatContext(_registry, [registration]);

        var configuration = new ConfigurationManager();
        configuration["Telegram:WebhookBaseUrl"] = "https://flowos.in.ua";
        configuration[ReleaseFlags.AccountTelegramSignIn.ConfigKey] = signInFlagOn ? "true" : "false";

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(Options.Create(new PlatformTelegramBotOptions
        {
            BotToken = "123:platform-bot",
            WebhookToken = "abc123",
            WebhookSecret = "secret",
            BotUsername = "flowos_bot",
        }));
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton(_cache);
        services.AddSingleton(botClientFactory);
        services.AddHealthChecks()
            .AddCheck<PlatformTelegramWebhookHealthCheck>(PlatformTelegramWebhookHealthCheck.CheckName, tags: ["deep"]);
        var provider = services.BuildServiceProvider();

        return new PlatformTelegramWebhookMonitorWorker(
            heartbeat, provider.GetRequiredService<HealthCheckService>(), new ReleaseFlagGate(configuration), NullLogger<PlatformTelegramWebhookMonitorWorker>.Instance);
    }

    [Fact]
    public async Task A_tick_completes_quietly_when_the_webhook_is_healthy()
    {
        var botClient = Substitute.For<ITelegramBotClient>();
        botClient.SendRequest<WebhookInfo>(Arg.Any<IRequest<WebhookInfo>>(), Arg.Any<CancellationToken>())
            .Returns(new WebhookInfo { Url = "https://flowos.in.ua/telegram/platform-webhook/abc123" });

        var worker = BuildWorker(_ => botClient);

        await worker.RunTickAsync(CancellationToken.None);
    }

    /// This is the whole point of #5430: a Degraded result must surface as a thrown exception, because
    /// that is what <see cref="PeriodicWorker"/> logs at Error — the level the existing Loki
    /// `"@l":"Error"` rule matches on. A tick that swallowed this instead would reproduce the exact bug
    /// the worker was written to fix.
    [Fact]
    public async Task A_tick_throws_when_the_webhook_is_degraded_so_the_base_class_logs_it_as_an_error()
    {
        var botClient = Substitute.For<ITelegramBotClient>();
        botClient.SendRequest<WebhookInfo>(Arg.Any<IRequest<WebhookInfo>>(), Arg.Any<CancellationToken>())
            .Returns(new WebhookInfo { Url = string.Empty });

        var worker = BuildWorker(_ => botClient);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => worker.RunTickAsync(CancellationToken.None));
        Assert.Contains("not registered", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    /// #8006 — one failed getWebhookInfo call opened an S2/P1 incident three times (2026-10-11, -16, -18), each gone
    /// within five minutes. A tick that finds only the call failing stays quiet.
    [Fact]
    public async Task One_failed_telegram_call_stays_quiet()
    {
        var calls = new TelegramCalls(() => throw new HttpRequestException("timeout"));
        var worker = BuildWorker(_ => calls.Bot);

        await worker.RunTickAsync(CancellationToken.None);
    }

    /// #8006 — a sustained fault is still loud: the Error carries the last failure, and the bot token a transport
    /// exception may have in its request URL is masked before the line is written.
    [Fact]
    public async Task Consecutive_failed_calls_throw_once_the_threshold_is_reached_with_the_masked_failure()
    {
        var calls = new TelegramCalls(
            () => throw new HttpRequestException("GET https://api.telegram.org/bot123:platform-bot/getWebhookInfo timed out"));
        var worker = BuildWorker(_ => calls.Bot);

        for (var tick = 1; tick < PlatformTelegramWebhookMonitorWorker.ConsecutiveApiErrorsBeforeAlert; tick++)
            await worker.RunTickAsync(CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => worker.RunTickAsync(CancellationToken.None));

        Assert.Contains("API error", ex.Message, StringComparison.Ordinal);
        Assert.Contains("HttpRequestException", ex.Message, StringComparison.Ordinal);
        Assert.Contains("timed out", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("123:platform-bot", ex.Message, StringComparison.Ordinal);
    }

    /// #8006 — "consecutive" means consecutive: a healthy tick in between starts the count again.
    [Fact]
    public async Task A_healthy_result_resets_the_count_of_failed_calls()
    {
        var calls = new TelegramCalls(() => throw new HttpRequestException("timeout"));
        var worker = BuildWorker(_ => calls.Bot);
        var belowThreshold = PlatformTelegramWebhookMonitorWorker.ConsecutiveApiErrorsBeforeAlert - 1;

        for (var tick = 0; tick < belowThreshold; tick++)
            await worker.RunTickAsync(CancellationToken.None);

        calls.Next = () => new WebhookInfo { Url = "https://flowos.in.ua/telegram/platform-webhook/abc123" };
        await worker.RunTickAsync(CancellationToken.None);

        calls.Next = () => throw new HttpRequestException("timeout");
        _cache.Remove(PlatformTelegramWebhookHealthCheck.CacheKey);
        for (var tick = 0; tick < belowThreshold; tick++)
            await worker.RunTickAsync(CancellationToken.None);
    }

    /// #8006 — only the call failing is tolerated. A webhook that is not registered, or points elsewhere, still
    /// throws on the first tick, and it also breaks a run of failed calls.
    [Theory]
    [InlineData("")]
    [InlineData("https://other.example/telegram/platform-webhook/abc123")]
    public async Task A_webhook_that_is_wrong_throws_on_the_first_tick(string registeredUrl)
    {
        var calls = new TelegramCalls(() => new WebhookInfo { Url = registeredUrl });
        var worker = BuildWorker(_ => calls.Bot);

        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.RunTickAsync(CancellationToken.None));
    }

    /// #8006 — a different failure between two failed calls means they were not consecutive.
    [Fact]
    public async Task A_wrong_webhook_between_failed_calls_restarts_the_count()
    {
        var calls = new TelegramCalls(() => throw new HttpRequestException("timeout"));
        var worker = BuildWorker(_ => calls.Bot);
        var belowThreshold = PlatformTelegramWebhookMonitorWorker.ConsecutiveApiErrorsBeforeAlert - 1;

        for (var tick = 0; tick < belowThreshold; tick++)
            await worker.RunTickAsync(CancellationToken.None);

        calls.Next = () => new WebhookInfo { Url = string.Empty };
        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.RunTickAsync(CancellationToken.None));

        calls.Next = () => throw new HttpRequestException("timeout");
        _cache.Remove(PlatformTelegramWebhookHealthCheck.CacheKey);
        for (var tick = 0; tick < belowThreshold; tick++)
            await worker.RunTickAsync(CancellationToken.None);
    }

    /// #9152 — the bot is hidden behind the flag, so a token Telegram refuses must not write an Error every tick: with the flag off
    /// the worker does not even ask Telegram.
    [Fact]
    public async Task A_tick_does_not_call_telegram_when_the_sign_in_flag_is_off()
    {
        var botClient = Substitute.For<ITelegramBotClient>();
        botClient.SendRequest<WebhookInfo>(Arg.Any<IRequest<WebhookInfo>>(), Arg.Any<CancellationToken>())
            .Returns<WebhookInfo>(_ => throw new InvalidOperationException("Unauthorized"));

        var worker = BuildWorker(_ => botClient, signInFlagOn: false);

        await worker.RunTickAsync(CancellationToken.None);

        await botClient.DidNotReceiveWithAnyArgs().SendRequest<WebhookInfo>(default!, default);
    }

    public void Dispose()
    {
        _cache.Dispose();
        _registry.Dispose();
    }

    /// A bot whose getWebhookInfo answers whatever <see cref="Next"/> says at the time of the call, so one test can
    /// walk the worker through a sequence of ticks.
    private sealed class TelegramCalls
    {
        public TelegramCalls(Func<WebhookInfo> next)
        {
            Next = next;
            Bot = Substitute.For<ITelegramBotClient>();
            Bot.SendRequest<WebhookInfo>(Arg.Any<IRequest<WebhookInfo>>(), Arg.Any<CancellationToken>())
                .Returns(_ => Next());
        }

        public Func<WebhookInfo> Next { get; set; }

        public ITelegramBotClient Bot { get; }
    }

    private sealed class DummyMeterFactory : IMeterFactory
    {
        private readonly List<Meter> _meters = [];

        public Meter Create(MeterOptions options)
        {
            var meter = new Meter(options.Name, options.Version);
            _meters.Add(meter);
            return meter;
        }

        public void Dispose()
        {
            foreach (var meter in _meters)
                meter.Dispose();
        }
    }
}
