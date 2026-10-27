// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace FlowOS.BuildingBlocks.Infrastructure.Persistence;

// ADR-0029 / #8799 — ONE lock for every decision about «who holds this hall for this window». A class slot (Scheduling) and a hall
// rental (Leasing) are two tables of two modules, so no constraint can hold the pair; both sides take this transaction-scoped
// advisory lock before they read the overlaps, so the second waits and then sees the first. Advisory locks belong to the database,
// not to a DbContext, which is why two contexts of two modules exclude each other here.
public static class HallWindowLock
{
    public static string Key(TenantId landlordTenantId, Guid hallId) => $"hall-window:{landlordTenantId.Value}:{hallId}";

    // The lock lives as long as a transaction, so one must exist: the caller's, or one opened here that the caller commits with its
    // SaveChanges (the returned transaction; null when the caller's own was used, or when the provider has no such lock).
    public static async Task<IDbContextTransaction?> AcquireAsync(
        DatabaseFacade database, TenantId landlordTenantId, Guid hallId, CancellationToken cancellationToken)
    {
        if (!database.IsNpgsql())
            return null;

        var owned = database.CurrentTransaction is null
            ? await database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false)
            : null;

        var key = Key(landlordTenantId, hallId);
        await database
            .ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken)
            .ConfigureAwait(false);

        return owned;
    }
}
