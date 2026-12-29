// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Application.Ports;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Messenger.Infrastructure.Persistence;

// #13761 — one set-based delete per table, across every space: a space's binding is tenant-owned, but the person being erased is one person in all of them.
internal sealed class MessengerPersonErasureStore : IMessengerPersonErasureStore
{
    private readonly MessengerDbContext _db;

    public MessengerPersonErasureStore(MessengerDbContext db) => _db = db;

    public async Task<int> DeleteAllOfAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var platform = await _db.PlatformMessengerBindings.Where(b => b.ActorId == actorId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        var space = await _db.MessengerIdentityBindings.Where(b => b.ActorId == actorId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        var codes = await _db.MessengerLinkCodes.Where(c => c.ActorId == actorId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        var instagram = await _db.PractitionerInstagramConnections.Where(c => c.ActorId == actorId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);

        return platform + space + codes + instagram;
    }
}
