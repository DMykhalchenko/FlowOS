// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Messenger.Infrastructure.Persistence;

internal sealed class MessengerLinkCodeRepository : IMessengerLinkCodeRepository
{
    private readonly MessengerDbContext _context;

    public MessengerLinkCodeRepository(MessengerDbContext context) => _context = context;

    // Scoped by tenant, always: a code minted in one studio must not bind a person in another.
    public Task<MessengerLinkCode?> FindByCodeAsync(TenantId tenantId, string code, CancellationToken cancellationToken) =>
        _context.MessengerLinkCodes
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Code == code, cancellationToken);

    public Task<MessengerLinkCode?> FindRedeemableForActorAsync(
        TenantId tenantId, PlatformActorId actorId, MessengerSurface surface, DateTimeOffset now,
        CancellationToken cancellationToken) =>
        _context.MessengerLinkCodes
            .Where(c => c.TenantId == tenantId
                && c.ActorId == actorId
                && c.Surface == surface
                && c.ConsumedAtUtc == null
                && c.ExpiresAtUtc > now)
            .OrderByDescending(c => c.IssuedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task AddAsync(MessengerLinkCode linkCode, CancellationToken cancellationToken) =>
        await _context.MessengerLinkCodes.AddAsync(linkCode, cancellationToken).ConfigureAwait(false);

    public async Task<bool> SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            // The xmin token didn't match — another Consume() on this row won the race between our
            // read and our write. Not an error: the caller treats this exactly like "already consumed".
            return false;
        }
    }
}
