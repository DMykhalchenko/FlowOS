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
}
