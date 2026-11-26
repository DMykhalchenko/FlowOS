// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Modules.Telegram.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Telegram.Infrastructure.Persistence;

internal sealed class TelegramAnnouncementChannelRepository : ITelegramAnnouncementChannelRepository
{
    private readonly TelegramDbContext _context;

    public TelegramAnnouncementChannelRepository(TelegramDbContext context) => _context = context;

    // Deliberately NOT filtering by tenant here — the actual "one group serves at most one tenant"
    // guarantee is the partial unique index on telegram_chat_id alone (see TelegramDbContext), and this
    // defensive check must see a channel any tenant registered, not only this one, to raise the same
    // clean domain error the index would otherwise surface as a raw constraint violation.
    public Task<TelegramAnnouncementChannel?> FindActiveByChatIdAsync(
        TenantId tenantId, long telegramChatId, CancellationToken cancellationToken) =>
        _context.TelegramAnnouncementChannels
            .FirstOrDefaultAsync(
                c => c.TelegramChatId == telegramChatId && c.Status == TelegramAnnouncementChannelStatus.Active,
                cancellationToken);

    public Task<TelegramAnnouncementChannel?> FindAsync(
        TenantId tenantId, TelegramAnnouncementChannelId id, CancellationToken cancellationToken) =>
        _context.TelegramAnnouncementChannels
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<TelegramAnnouncementChannel>> ListByTenantAsync(
        TenantId tenantId, CancellationToken cancellationToken) =>
        await _context.TelegramAnnouncementChannels
            .Where(c => c.TenantId == tenantId)
            .OrderByDescending(c => c.RegisteredAtUtc).ThenBy(c => c.Id) // #11449
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task AddAsync(TelegramAnnouncementChannel channel, CancellationToken cancellationToken) =>
        await _context.TelegramAnnouncementChannels.AddAsync(channel, cancellationToken).ConfigureAwait(false);

    public Task SaveChangesAsync(CancellationToken cancellationToken) =>
        _context.SaveChangesAsync(cancellationToken);
}
