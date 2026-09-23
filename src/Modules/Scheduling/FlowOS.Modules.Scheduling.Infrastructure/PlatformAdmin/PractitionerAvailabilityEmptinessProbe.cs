// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Scheduling.Infrastructure.PlatformAdmin;

/// <summary>#6078. Keyed by <c>ActorId</c> directly (IPlatformOwned — cross-studio) — any row means the practitioner recorded an Unavailable range.</summary>
public sealed class PractitionerAvailabilityEmptinessProbe : IEmptinessProbe
{
    private readonly SchedulingDbContext _db;

    public PractitionerAvailabilityEmptinessProbe(SchedulingDbContext db) => _db = db;

    public string SourceName => "Scheduling.PractitionerAvailability";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.PractitionerAvailabilities
            .AnyAsync(a => a.ActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
