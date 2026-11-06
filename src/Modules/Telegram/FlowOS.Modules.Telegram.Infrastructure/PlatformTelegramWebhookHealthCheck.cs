// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Telegram.Application;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Telegram.Bot;

namespace FlowOS.Modules.Telegram.Infrastructure;

/// #5399 — the platform bot has no connect flow to hang a `SetWebhook` call off of the way the
/// per-tenant bot does in `ConnectTelegramBotHandler`, so registering it is a manual, undocumented
/// step that was found lost in prod. This is the platform counterpart to
/// <see cref="TelegramWebhookHealthCheck"/>, and deliberately goes one check further: it also
/// compares the registered URL against the one this stand expects, so a webhook silently left
/// pointing at another stand is a finding rather than a pass — a bare "is something registered"
/// check would not have caught that.
public sealed class PlatformTelegramWebhookHealthCheck : IHealthCheck
{
    /// The name this check is registered under (`Program.cs`) — shared so <see
    /// cref="PlatformTelegramWebhookMonitorWorker"/> can ask <c>HealthCheckService</c> for this one entry
    /// by name rather than duplicating the literal. <c>AddCheck&lt;T&gt;</c> does not make T resolvable
    /// via plain <c>GetService&lt;T&gt;</c> — only via the health check pipeline — so the worker goes
    /// through <c>HealthCheckService</c> rather than injecting this type directly (#5430).
    public const string CheckName = "platform-telegram-webhook";

    internal const string CacheKey = "platform_telegram_webhook_health";

    /// <summary>
    /// #8006 — the key of the <see cref="HealthCheckResult.Data"/> entry that marks a Degraded result as
    /// "the getWebhookInfo call itself failed", with the failure as its value. The monitor reads this key
    /// rather than the description's wording, so rewording the message cannot turn a transient call failure
    /// back into an immediate incident, nor an unregistered webhook into a tolerated one.
    /// </summary>
    internal const string ApiErrorDataKey = "api_error";

    /// <summary>
    /// #5430 — when the queue first became non-empty, tracked ACROSS calls (unlike <see cref="CacheKey"/>,
    /// which is a 60s throttle on the Telegram API call itself). Cleared the moment the queue drains.
    /// </summary>
    internal const string PendingSinceCacheKey = "platform_telegram_webhook_pending_since";

    /// <summary>
    /// #5419 — how long a delivery error may be in the past and still count as "now". Telegram retries a
    /// failing update every minute or two, so an error older than this on a queue that is still non-empty
    /// means the backlog is being worked through, not that it is jammed.
    /// </summary>
    internal static readonly TimeSpan RecentErrorWindow = TimeSpan.FromMinutes(10);

    /// What one getWebhookInfo call tells us. Cached whole, because the delivery half is answered by the
    /// same call the URL half already makes — the check was throwing these two fields away (#5419).
    internal sealed record WebhookSnapshot(string? Url, int PendingUpdateCount, DateTime? LastErrorDate, string? LastErrorMessage);

    private readonly IOptions<PlatformTelegramBotOptions> _options;
    private readonly IConfiguration _configuration;
    private readonly IMemoryCache _cache;
    private readonly ILogger<PlatformTelegramWebhookHealthCheck> _logger;
    private readonly Func<string, ITelegramBotClient> _botClientFactory;
    private readonly TimeProvider _clock;

    public PlatformTelegramWebhookHealthCheck(
        IOptions<PlatformTelegramBotOptions> options,
        IConfiguration configuration,
        IMemoryCache cache,
        ILogger<PlatformTelegramWebhookHealthCheck> logger,
        Func<string, ITelegramBotClient>? botClientFactory = null,
        TimeProvider? clock = null)
    {
        _options = options;
        _configuration = configuration;
        _cache = cache;
        _logger = logger;
        _botClientFactory = botClientFactory ?? (token => new TelegramBotClient(token));
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var config = _options.Value;
        if (!config.IsConfigured)
            return HealthCheckResult.Healthy("Platform bot not configured.");

        var webhookBaseUrl = _configuration["Telegram:WebhookBaseUrl"];
        if (string.IsNullOrWhiteSpace(webhookBaseUrl))
        {
            return HealthCheckResult.Degraded(
                "Telegram:WebhookBaseUrl is not set — cannot name the URL the platform webhook is expected to point at.");
        }

        var expectedUrl = $"{webhookBaseUrl.TrimEnd('/')}/telegram/platform-webhook/{config.WebhookToken}";

        return await CheckAsync(config.BotToken!, expectedUrl, cancellationToken);
    }

    internal async Task<HealthCheckResult> CheckAsync(
        string botToken, string expectedUrl, CancellationToken cancellationToken)
    {
        if (!_cache.TryGetValue(CacheKey, out WebhookSnapshot? snapshot) || snapshot is null)
        {
            try
            {
                var bot = _botClientFactory(botToken);
                var info = await bot.GetWebhookInfo(cancellationToken);
                snapshot = new WebhookSnapshot(
                    info.Url, info.PendingUpdateCount, info.LastErrorDate, info.LastErrorMessage);
                _cache.Set(CacheKey, snapshot, TimeSpan.FromSeconds(60));
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to check webhook info for the platform Telegram bot");

                // The bot token sits in the request URL of a Telegram call, so a transport exception's message can
                // carry it; this text ends up in an Error line, so it is masked before it leaves here.
                var failure = $"{ex.GetType().Name}: {ex.Message.Replace(botToken, "***", StringComparison.Ordinal)}";
                return HealthCheckResult.Degraded(
                    $"Platform bot webhook: API error — expected {Redact(expectedUrl)}",
                    exception: null,
                    data: new Dictionary<string, object> { [ApiErrorDataKey] = failure });
            }
        }

        if (string.IsNullOrEmpty(snapshot.Url))
            return HealthCheckResult.Degraded($"Platform bot webhook not registered — expected {Redact(expectedUrl)}");

        if (!string.Equals(snapshot.Url, expectedUrl, StringComparison.Ordinal))
        {
            var registered = Redact(snapshot.Url);
            var expected = Redact(expectedUrl);
            // With the token masked, an address that differs only in its token reads the same on both
            // sides — say so, or the line describes a mismatch nobody can see.
            return HealthCheckResult.Degraded(registered == expected
                ? $"Platform bot webhook points at {registered} with a different token than expected"
                : $"Platform bot webhook points at {registered}, expected {expected}");
        }

        // #5430 — track how long the queue has stayed non-empty, independent of the 60s API-call
        // throttle above: a stall that outlasts RecentErrorWindow makes LastErrorDate go stale even
        // though nothing has actually recovered, and reading only the most recent sample let a stalled
        // queue read Healthy for as long as the stall ran (#5419's own control test codified this gap
        // rather than covering it). Cleared the instant the queue drains, so an ordinary backlog that
        // comes and goes never accumulates a false "since".
        DateTimeOffset? pendingSince = null;
        if (snapshot.PendingUpdateCount > 0)
        {
            if (!_cache.TryGetValue(PendingSinceCacheKey, out DateTimeOffset since))
            {
                since = _clock.GetUtcNow();
                _cache.Set(PendingSinceCacheKey, since);
            }

            pendingSince = since;
        }
        else
        {
            _cache.Remove(PendingSinceCacheKey);
        }

        // #5419 — registered, correct, and completely stalled is a real state, and it is the one that
        // took every Telegram door down while every instrument reported healthy. The two fields are
        // required TOGETHER and neither is sufficient alone: a queue with items and no recent error is
        // draining normally, and a recent error with an empty queue is a blip that already cleared.
        // Both at once is Telegram trying, failing, and not getting past it — and because delivery is
        // ordered, that one update is holding back every later one, from everyone.
        if (IsDeliveryStalled(snapshot, pendingSince))
        {
            return HealthCheckResult.Degraded(
                $"Platform bot webhook is registered but delivery is stalled: {snapshot.PendingUpdateCount} "
                + $"update(s) pending, last error {snapshot.LastErrorMessage} at {snapshot.LastErrorDate:O}. "
                + "Telegram redelivers in order, so this blocks every later update.");
        }

        return HealthCheckResult.Healthy();
    }

    // #7271 — the last path segment of the webhook address IS the webhook token. A description is thrown by
    // PlatformTelegramWebhookMonitorWorker into an Error log line and can be returned by a health endpoint,
    // so the address is named without it: host and path are what a reader needs to tell a wrong stand from
    // a wrong route.
    internal static string Redact(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return "<unreadable address>";

        var path = uri.AbsolutePath.TrimEnd('/');
        var cut = path.LastIndexOf('/');
        return cut < 0 || cut == path.Length - 1
            ? $"{uri.Scheme}://{uri.Authority}{path}"
            : $"{uri.Scheme}://{uri.Authority}{path[..(cut + 1)]}***";
    }

    internal bool IsDeliveryStalled(WebhookSnapshot snapshot, DateTimeOffset? pendingSince)
    {
        if (snapshot.PendingUpdateCount <= 0)
            return false;

        // Fast signal: a fresh delivery error alongside a non-empty queue.
        // #5430 — `LastErrorDate` arrives from Telegram.Bot as a bare `DateTime`. Its `Kind` is `Utc`
        // with the client version in use today, but nothing here is entitled to assume that stays true:
        // `new DateTimeOffset(DateTime)` throws for `Kind == Local`, and the try/catch above wraps only
        // the API call, not this comparison — so a serializer change would turn a reliability check into
        // an unhandled failure. `SpecifyKind` removes the dependency at no cost.
        if (snapshot.LastErrorDate is { } lastError)
        {
            var lastErrorUtc = new DateTimeOffset(DateTime.SpecifyKind(lastError, DateTimeKind.Utc));
            if (_clock.GetUtcNow() - lastErrorUtc <= RecentErrorWindow)
                return true;
        }

        // Slow signal: the queue has stayed non-empty longer than a normal backlog ever takes to drain,
        // even though the most recent sample's error has gone stale — the case #5430 found unhandled.
        return pendingSince is { } since && _clock.GetUtcNow() - since > RecentErrorWindow;
    }
}
