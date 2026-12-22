// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.DeviceSessions;

internal sealed class FirstPartyAccountReader(PlatformDbContext db) : IFirstPartyAccountReader
{
    public async Task<FirstPartyAccountState?> ReadAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var id = actorId.Value;
        var row = await db.Users.AsNoTracking()
            .Where(u => u.Id == id)
            .Select(u => new { u.SecurityStamp, Usable = u.DeletedAtUtc == null && u.OperatorLockKind == null })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return row is null ? null : new FirstPartyAccountState(row.SecurityStamp ?? string.Empty, row.Usable);
    }
}
