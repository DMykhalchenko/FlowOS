// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Telegram.Application.Ports;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Telegram.Infrastructure.Persistence;

// #12080 — one set-based delete per table, across every space: a space's binding is tenant-owned, but the person being erased is one person in all of them.
internal sealed class TelegramPersonErasureStore : ITelegramPersonErasureStore
{
    private readonly TelegramDbContext _db;

    public TelegramPersonErasureStore(TelegramDbContext db) => _db = db;

    public async Task<(int Platform, int Space)> DeleteBindingsOfAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var platform = await _db.PlatformTelegramBindings
            .Where(b => b.ActorId == actorId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        var space = await _db.TelegramIdentityBindings
            .Where(b => b.ActorId == actorId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        return (platform, space);
    }
}
