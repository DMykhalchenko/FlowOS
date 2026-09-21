// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.PlatformAdmin;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Telegram.Infrastructure.PlatformAdmin;

// Reads a studio's bot for someone who is NOT the studio (ADR-0022 §3), hence the [CrossTenantRead] interface.
// Projected in SQL so the bot token, webhook token and webhook secret are never even materialised.
public sealed class PlatformAdminTelegramBotRepository : IPlatformAdminTelegramBotRepository
{
    private readonly TelegramDbContext _db;

    public PlatformAdminTelegramBotRepository(TelegramDbContext db) => _db = db;

    // One config per tenant (unique index on tenant_id). UpdatedAtUtc is the moment of the last change, which for
    // a disabled config is the moment it was disabled — Reconnect is what re-enables it.
    public Task<StudioTelegramBot?> FindForStudioAsync(Guid studioId, CancellationToken cancellationToken)
    {
        var tenant = new TenantId(studioId);
        return _db.TelegramBotConfigs.AsNoTracking()
            .Where(c => c.TenantId == tenant)
            .Select(c => new StudioTelegramBot(
                c.IsEnabled, c.CreatedAtUtc, c.IsEnabled ? null : c.UpdatedAtUtc))
            .FirstOrDefaultAsync(cancellationToken);
    }
}
