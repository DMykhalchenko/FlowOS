// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Practitioner.Infrastructure.PlatformAdmin;

// #5975, action A / DEC-137 §4/§5 — the merge's practitioner-profile-conflict check. Read-only; the MOVE
// of a profile onto the survivor when only the retired account holds one is #6090's own IOutboxEventHandler
// for PlatformAccountsMerged, not this probe's job.
public sealed class PractitionerProfileConflictProbe : IPractitionerProfileConflictProbe
{
    private readonly PractitionerDbContext _db;

    public PractitionerProfileConflictProbe(PractitionerDbContext db) => _db = db;

    public async Task<bool> HasProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
        await _db.PractitionerProfiles.AsNoTracking()
            .AnyAsync(p => p.ActorId == actorId, cancellationToken).ConfigureAwait(false);
}
