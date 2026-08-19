// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Telegram.Bot;

namespace FlowOS.Modules.Telegram.Infrastructure;

// Asks Telegram which bot our token belongs to (#2570), so a deep link can be addressed to it.
internal sealed class TelegramBotIdentityProvider : ITelegramBotIdentityProvider
{
    private readonly TelegramDbContext _db;
    private readonly ILogger<TelegramBotIdentityProvider> _logger;

    public TelegramBotIdentityProvider(TelegramDbContext db, ILogger<TelegramBotIdentityProvider> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<string?> GetBotUsernameAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        var config = await _db.TelegramBotConfigs
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.IsEnabled, cancellationToken)
            .ConfigureAwait(false);

        // The studio has not connected a bot at all. There is no link to build, and the surface must say
        // that rather than hand the person a t.me/ URL pointing nowhere.
        if (config is null)
            return null;

        try
        {
            var me = await new TelegramBotClient(config.BotToken)
                .GetMe(cancellationToken)
                .ConfigureAwait(false);

            return me.Username;
        }
        catch (Exception ex)
        {
            // A revoked or mistyped bot token. Returning null degrades to "cannot connect right now",
            // which is the truth — better than a link that silently leads to a bot we do not run.
            _logger.LogWarning(ex, "Could not resolve the bot username for tenant {TenantId}", tenantId);
            return null;
        }
    }
}
