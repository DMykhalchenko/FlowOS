// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Shop.Infrastructure.Persistence;

// #12073 / ADR-0029 — the loser of a race on a product or an order row is refused by its row version (xmin) instead of overwriting the
// winner: no oversold stock, no order both issued and cancelled. The tracker is cleared so a retry reloads the winner's state rather
// than the stale instance it already tracks.
internal static class ShopSave
{
    public static async Task SaveAsync(ShopDbContext db, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            throw new InvalidOperationException(DomainErrorCodes.Shop.ConcurrentChange);
        }
    }
}
