// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Modules.Platform.Infrastructure.Identity;

/// <summary>
/// #5991 — recognises the database arbiter of "one confirmed holder per number" resolving a race.
/// Every write door asks <see cref="AccountPhoneConflictLookup"/> first, but that check-then-write is
/// not atomic; two doors can both pass it, and the unique index is what refuses the second. That is a
/// refusal, not a fault, so callers translate it into the answer they already give for a conflict.
/// </summary>
public static class ConfirmedPhoneUniqueViolation
{
    public const string IndexName = "ux_aspnetusers_confirmed_phone";

    public static bool Is(DbUpdateException exception)
        => exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg
            && pg.ConstraintName == IndexName;
}
