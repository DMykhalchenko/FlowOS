// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.LearningPaths.Application.Queries;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.LearningPaths.Infrastructure.Persistence;

internal static class LearningPathsSave
{
    // The plan's row version moved under the read (ADR-0029): the tracker is cleared so the retry reads the winner's row instead of the stale
    // entities this attempt already tracks.
    public static async Task SaveAsync(DbContext db, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            db.ChangeTracker.Clear();
            throw new InvalidOperationException(LearningPathConflict.Code, ex);
        }
    }
}
