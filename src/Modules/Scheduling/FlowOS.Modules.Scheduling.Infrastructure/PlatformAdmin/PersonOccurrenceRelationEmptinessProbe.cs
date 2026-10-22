// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Scheduling.Infrastructure.PlatformAdmin;

/// <summary>DEC-377 / #8294. Keyed by <c>ActorId</c> directly (IPlatformOwned) — any row means the person leads, is booked on, or is queued for an occurrence.</summary>
public sealed class PersonOccurrenceRelationEmptinessProbe : IEmptinessProbe
{
    private readonly SchedulingDbContext _db;

    public PersonOccurrenceRelationEmptinessProbe(SchedulingDbContext db) => _db = db;

    public string SourceName => "Scheduling.PersonOccurrenceRelation";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.PersonOccurrenceRelations
            .AnyAsync(r => r.ActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
