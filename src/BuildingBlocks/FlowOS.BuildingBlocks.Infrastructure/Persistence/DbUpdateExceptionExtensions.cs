// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.BuildingBlocks.Infrastructure.Persistence;

public static class DbUpdateExceptionExtensions
{
    // PostgreSQL's 23505. The application layer must not learn what that is (it would then carry the provider
    // with it), so an Infrastructure repository answers «was it a duplicate» with a bool and uses this to know.
    public static bool IsUniqueViolation(this DbUpdateException exception)
        => exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    // PostgreSQL's 40P01 (this transaction was chosen as the deadlock victim) and 40001 (a serialization failure). The whole
    // transaction was rolled back and NOBODY else did what it was about to do. The EF provider for EF 11 reports both as a
    // DbUpdateConcurrencyException — «another writer won» — where the EF 10 one reported a plain DbUpdateException wrapped in a
    // transient-failure InvalidOperationException. A catch that tells the user a specific fact («already accepted», «no longer
    // offered») must not catch this: add `when (!ex.IsDatabaseAbort())`. Walks the whole chain because the wrapper differs by version.
    public static bool IsDatabaseAbort(this Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException { SqlState: PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure })
                return true;
        }

        return false;
    }
}
