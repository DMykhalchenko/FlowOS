// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Telegram.Infrastructure;

internal sealed class TelegramBotConfigurationProvider : ITelegramBotConfigurationProvider
{
    private readonly TelegramDbContext _db;

    public TelegramBotConfigurationProvider(TelegramDbContext db) => _db = db;

    public async Task<TelegramBotConfiguration?> GetByTenantIdAsync(
        TenantId tenantId,
        CancellationToken cancellationToken)
    {
        var config = await _db.TelegramBotConfigs
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.IsEnabled, cancellationToken)
            .ConfigureAwait(false);

        return config is null
            ? null
            : new TelegramBotConfiguration(
                config.TenantId,
                config.WebhookSecret,
                config.DefaultLocale,
                config.EnabledCommands);
    }

    public async Task<TelegramBotConfiguration?> GetByWebhookTokenAsync(
        string webhookToken,
        CancellationToken cancellationToken)
    {
        var config = await _db.TelegramBotConfigs
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.WebhookToken == webhookToken && c.IsEnabled, cancellationToken)
            .ConfigureAwait(false);

        return config is null
            ? null
            : new TelegramBotConfiguration(
                config.TenantId,
                config.WebhookSecret,
                config.DefaultLocale,
                config.EnabledCommands);
    }
}
