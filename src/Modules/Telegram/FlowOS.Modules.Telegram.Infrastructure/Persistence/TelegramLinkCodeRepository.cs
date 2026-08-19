// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Telegram.Infrastructure.Persistence;

internal sealed class TelegramLinkCodeRepository : ITelegramLinkCodeRepository
{
    private readonly TelegramDbContext _context;

    public TelegramLinkCodeRepository(TelegramDbContext context) => _context = context;

    // Scoped by tenant, always: a code minted in one studio must not bind a person in another.
    public Task<TelegramLinkCode?> FindByCodeAsync(TenantId tenantId, string code, CancellationToken cancellationToken) =>
        _context.TelegramLinkCodes
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Code == code, cancellationToken);

    public Task<TelegramLinkCode?> FindRedeemableForActorAsync(
        TenantId tenantId, PlatformActorId actorId, DateTimeOffset now, CancellationToken cancellationToken) =>
        _context.TelegramLinkCodes
            .Where(c => c.TenantId == tenantId
                && c.ActorId == actorId
                && c.ConsumedAtUtc == null
                && c.ExpiresAtUtc > now)
            .OrderByDescending(c => c.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task AddAsync(TelegramLinkCode linkCode, CancellationToken cancellationToken) =>
        await _context.TelegramLinkCodes.AddAsync(linkCode, cancellationToken).ConfigureAwait(false);

    public async Task<bool> SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            // The xmin token didn't match — another Consume() on this row won the race between our read
            // and our write. Not an error: the caller treats this exactly like "already consumed".
            return false;
        }
    }
}
