// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Identity;

// #5423 — the one place that knows which accounts the platform operates. Platform owns FlowOSUser, so
// Platform answers the question; the modules that need the answer see only the BuildingBlocks contract.
//
// The account id IS the PlatformActorId — that is the identity relation the whole design turns on, and
// it is what lets a marker on the account exclude a PractitionerProfile and a StudentProfile alike,
// without either module learning that accounts exist.
public sealed class InternalActorDirectory : IInternalActorDirectory
{
    private readonly PlatformDbContext _db;

    public InternalActorDirectory(PlatformDbContext db) => _db = db;

    // AsNoTracking: this is a read of a handful of ids for a filter, never something to write back.
    public async Task<IReadOnlyCollection<PlatformActorId>> GetInternalActorIdsAsync(
        CancellationToken cancellationToken)
    {
        var ids = await _db.Users
            .AsNoTracking()
            .Where(u => u.InternalAccountReason != null)
            .Select(u => u.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. ids.Select(PlatformActorId.From)];
    }
}
