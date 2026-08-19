// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.MiniApp;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Telegram.Infrastructure;

internal sealed class TelegramMiniAppAuthService : ITelegramMiniAppAuthService
{
    private readonly TelegramDbContext _db;
    private readonly ILogger<TelegramMiniAppAuthService> _logger;

    public TelegramMiniAppAuthService(TelegramDbContext db, ILogger<TelegramMiniAppAuthService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<TelegramInitDataValidationResult> ValidateAsync(
        TenantId tenantId,
        string initData,
        CancellationToken cancellationToken)
    {
        var botConfig = await _db.TelegramBotConfigs
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.IsEnabled, cancellationToken)
            .ConfigureAwait(false);

        if (botConfig is null)
        {
            _logger.LogWarning("Mini app auth attempted for unconfigured tenant {TenantId}", tenantId);
            return new TelegramInitDataValidationResult(false, null);
        }

        return TelegramInitDataValidator.Validate(initData, botConfig.BotToken);
    }
}
