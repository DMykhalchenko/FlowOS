// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Telegram.Infrastructure;

internal sealed class TelegramBotConfigRepository : ITelegramBotConfigRepository
{
    private readonly TelegramDbContext _db;

    public TelegramBotConfigRepository(TelegramDbContext db) => _db = db;

    public Task<TelegramBotConfig?> FindByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
        => _db.TelegramBotConfigs
            .FirstOrDefaultAsync(c => c.TenantId == tenantId, cancellationToken);

    public async Task AddAsync(TelegramBotConfig config, CancellationToken cancellationToken)
    {
        await _db.TelegramBotConfigs.AddAsync(config, cancellationToken);
    }

    public Task SaveAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
