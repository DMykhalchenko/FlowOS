// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Telegram.Bot;

namespace FlowOS.Modules.Telegram.Infrastructure;

public sealed class TelegramWebhookHealthCheck : IHealthCheck
{
    private readonly TelegramDbContext _db;
    private readonly IMemoryCache _cache;
    private readonly ILogger<TelegramWebhookHealthCheck> _logger;
    private readonly Func<string, ITelegramBotClient> _botClientFactory;

    public TelegramWebhookHealthCheck(
        TelegramDbContext db,
        IMemoryCache cache,
        ILogger<TelegramWebhookHealthCheck> logger,
        Func<string, ITelegramBotClient>? botClientFactory = null)
    {
        _db = db;
        _cache = cache;
        _logger = logger;
        _botClientFactory = botClientFactory ?? (token => new TelegramBotClient(token));
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var botConfigs = await GetEnabledConfigsAsync(cancellationToken);

        if (botConfigs.Count == 0)
            return HealthCheckResult.Healthy("No active bot configurations.");

        return await CheckConfigsAsync(botConfigs, cancellationToken);
    }

    internal async Task<HealthCheckResult> CheckConfigsAsync(
        IReadOnlyList<TelegramBotConfig> botConfigs,
        CancellationToken cancellationToken)
    {
        var degraded = new List<string>();

        foreach (var config in botConfigs)
        {
            var cacheKey = $"telegram_webhook_health_{config.Id}";

            if (!_cache.TryGetValue(cacheKey, out bool isRegistered))
            {
                try
                {
                    var bot = _botClientFactory(config.BotToken);
                    var info = await bot.GetWebhookInfo(cancellationToken);
                    isRegistered = !string.IsNullOrEmpty(info.Url);
                    _cache.Set(cacheKey, isRegistered, TimeSpan.FromSeconds(60));
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to check webhook info for bot config {BotConfigId}", config.Id);
                    degraded.Add($"tenant:{config.TenantId} — API error");
                    continue;
                }
            }

            if (!isRegistered)
                degraded.Add($"tenant:{config.TenantId} — webhook not registered");
        }

        if (degraded.Count > 0)
            return HealthCheckResult.Degraded(string.Join("; ", degraded));

        return HealthCheckResult.Healthy();
    }

    private Task<List<TelegramBotConfig>> GetEnabledConfigsAsync(CancellationToken cancellationToken)
        => _db.TelegramBotConfigs.Where(c => c.IsEnabled).ToListAsync(cancellationToken);
}
