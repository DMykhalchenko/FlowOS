// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

// #6232 — "is this person a practitioner", not "is their page public", so Draft and Suspended still count.
// A DELETED profile does not: PractitionerProfile.Delete() is a soft delete that leaves the row, and without
// this filter a request would be addressed to someone who is gone, sitting in an inbox nobody will open while
// it takes one of the student's open-request places.
public sealed class PractitionerExistenceProbe : IPractitionerExistenceProbe
{
    private readonly PractitionerDbContext _db;

    public PractitionerExistenceProbe(PractitionerDbContext db) => _db = db;

    public async Task<bool> IsPractitionerAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
        await _db.PractitionerProfiles.AsNoTracking()
            .AnyAsync(p => p.ActorId == actorId && p.Status != PractitionerStatus.Deleted, cancellationToken)
            .ConfigureAwait(false);
}
