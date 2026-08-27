// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Telegram.Infrastructure.Persistence;

internal sealed class TelegramGroupLinkCodeRepository : ITelegramGroupLinkCodeRepository
{
    private readonly TelegramDbContext _context;

    public TelegramGroupLinkCodeRepository(TelegramDbContext context) => _context = context;

    public Task<TelegramGroupLinkCode?> FindByCodeAsync(TenantId tenantId, string code, CancellationToken cancellationToken) =>
        _context.TelegramGroupLinkCodes
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Code == code, cancellationToken);

    public Task<TelegramGroupLinkCode?> FindRedeemableForActorAsync(
        TenantId tenantId, PlatformActorId actorId, DateTimeOffset now, CancellationToken cancellationToken) =>
        _context.TelegramGroupLinkCodes
            .Where(c => c.TenantId == tenantId
                && c.IssuedByActorId == actorId
                && c.ConsumedAtUtc == null
                && c.ExpiresAtUtc > now)
            .OrderByDescending(c => c.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task AddAsync(TelegramGroupLinkCode linkCode, CancellationToken cancellationToken) =>
        await _context.TelegramGroupLinkCodes.AddAsync(linkCode, cancellationToken).ConfigureAwait(false);

    // Same optimistic-concurrency contract as TelegramLinkCodeRepository (#2591): the xmin token didn't
    // match, meaning another Consume() on this row won the race between our read and our write. The
    // caller treats this exactly like "already consumed".
    public async Task<bool> SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }
}
