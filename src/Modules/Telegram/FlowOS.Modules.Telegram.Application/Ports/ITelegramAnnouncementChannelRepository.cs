// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Modules.Telegram.Domain.ValueObjects;

namespace FlowOS.Modules.Telegram.Application.Ports;

public interface ITelegramAnnouncementChannelRepository
{
    // The defensive existence check ahead of Register (#4527) — the actual race-safe guarantee is a
    // partial unique index on TelegramChatId WHERE Status = 'Active' at the database (T3), so this only
    // needs to catch the ordinary case with a clean domain error instead of a raw constraint violation.
    Task<TelegramAnnouncementChannel?> FindActiveByChatIdAsync(
        TenantId tenantId, long telegramChatId, CancellationToken cancellationToken);

    Task<TelegramAnnouncementChannel?> FindAsync(
        TenantId tenantId, TelegramAnnouncementChannelId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<TelegramAnnouncementChannel>> ListByTenantAsync(
        TenantId tenantId, CancellationToken cancellationToken);

    Task AddAsync(TelegramAnnouncementChannel channel, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
