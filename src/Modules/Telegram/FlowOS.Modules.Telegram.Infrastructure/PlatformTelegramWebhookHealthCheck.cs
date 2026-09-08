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

    private readonly IOptions<PlatformTelegramBotOptions> _options;
    private readonly IConfiguration _configuration;
    private readonly IMemoryCache _cache;
    private readonly ILogger<PlatformTelegramWebhookHealthCheck> _logger;
    private readonly Func<string, ITelegramBotClient> _botClientFactory;

    public PlatformTelegramWebhookHealthCheck(
        IOptions<PlatformTelegramBotOptions> options,
        IConfiguration configuration,
        IMemoryCache cache,
        ILogger<PlatformTelegramWebhookHealthCheck> logger,
        Func<string, ITelegramBotClient>? botClientFactory = null)
    {
        _options = options;
        _configuration = configuration;
        _cache = cache;
        _logger = logger;
        _botClientFactory = botClientFactory ?? (token => new TelegramBotClient(token));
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
        if (!_cache.TryGetValue(CacheKey, out string? actualUrl))
        {
            try
            {
                var bot = _botClientFactory(botToken);
                var info = await bot.GetWebhookInfo(cancellationToken);
                actualUrl = info.Url;
                _cache.Set(CacheKey, actualUrl, TimeSpan.FromSeconds(60));
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to check webhook info for the platform Telegram bot");
                return HealthCheckResult.Degraded($"Platform bot webhook: API error — expected {expectedUrl}");
            }
        }

        if (string.IsNullOrEmpty(actualUrl))
            return HealthCheckResult.Degraded($"Platform bot webhook not registered — expected {expectedUrl}");

        if (!string.Equals(actualUrl, expectedUrl, StringComparison.Ordinal))
        {
            return HealthCheckResult.Degraded(
                $"Platform bot webhook points at {actualUrl}, expected {expectedUrl}");
        }

        return HealthCheckResult.Healthy();
    }
}
