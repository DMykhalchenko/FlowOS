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
    private const string CacheKey = "platform_telegram_webhook_health";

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
                return HealthCheckResult.Degraded($"Platform bot webhook: API error — expected {expectedUrl}");
            }
        }

        if (string.IsNullOrEmpty(snapshot.Url))
            return HealthCheckResult.Degraded($"Platform bot webhook not registered — expected {expectedUrl}");

        if (!string.Equals(snapshot.Url, expectedUrl, StringComparison.Ordinal))
        {
            return HealthCheckResult.Degraded(
                $"Platform bot webhook points at {snapshot.Url}, expected {expectedUrl}");
        }

        // #5419 — registered, correct, and completely stalled is a real state, and it is the one that
        // took every Telegram door down while every instrument reported healthy. The two fields are
        // required TOGETHER and neither is sufficient alone: a queue with items and no recent error is
        // draining normally, and a recent error with an empty queue is a blip that already cleared.
        // Both at once is Telegram trying, failing, and not getting past it — and because delivery is
        // ordered, that one update is holding back every later one, from everyone.
        if (IsDeliveryStalled(snapshot))
        {
            return HealthCheckResult.Degraded(
                $"Platform bot webhook is registered but delivery is stalled: {snapshot.PendingUpdateCount} "
                + $"update(s) pending, last error {snapshot.LastErrorMessage} at {snapshot.LastErrorDate:O}. "
                + "Telegram redelivers in order, so this blocks every later update.");
        }

        return HealthCheckResult.Healthy();
    }

    internal bool IsDeliveryStalled(WebhookSnapshot snapshot)
        => snapshot.PendingUpdateCount > 0
           && snapshot.LastErrorDate is { } lastError
           && _clock.GetUtcNow() - new DateTimeOffset(lastError, TimeSpan.Zero) <= RecentErrorWindow;
}
