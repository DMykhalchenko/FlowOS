// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Gamification.Application.Queries;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Modules.Gamification.Infrastructure.Persistence;

internal static class GamificationSave
{
    // The unique indexes that hold «once per source / once per type» (GamificationDbContext). Matched by NAME, not by the bare
    // SQLSTATE: 23505 covers every unique violation, and calling an unrelated one «already granted» would be a confident lie.
    private static readonly HashSet<string> OncePerKeyIndexes = new(StringComparer.Ordinal)
    {
        "uq_achievements_tenant_subject_type",
        "uq_point_transactions_tenant_subject_source",
        "uq_reward_grants_tenant_subject_source",
        "uq_attended_visits_tenant_subject_source",
    };

    // The tracker is cleared so the retry reads the winner's row instead of finding the rejected insert it already tracks.
    public static async Task SaveAsync(DbContext db, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg
                                           && pg.ConstraintName is not null && OncePerKeyIndexes.Contains(pg.ConstraintName))
        {
            db.ChangeTracker.Clear();
            throw new InvalidOperationException(GamificationConflict.Code, ex);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            // A row version that moved under the read (AttendedVisit, ADR-0029): the same retry, from a fresh read.
            db.ChangeTracker.Clear();
            throw new InvalidOperationException(GamificationConflict.Code, ex);
        }
    }
}
