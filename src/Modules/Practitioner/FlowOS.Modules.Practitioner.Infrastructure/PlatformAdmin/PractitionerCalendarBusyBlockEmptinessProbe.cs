// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Practitioner.Infrastructure.PlatformAdmin;

/// <summary>#6078. Keyed by <c>ActorId</c> directly — any row means a pull-sync found a busy interval on the practitioner's own personal calendar.</summary>
public sealed class PractitionerCalendarBusyBlockEmptinessProbe : IEmptinessProbe
{
    private readonly PractitionerDbContext _db;

    public PractitionerCalendarBusyBlockEmptinessProbe(PractitionerDbContext db) => _db = db;

    public string SourceName => "Practitioner.PractitionerCalendarBusyBlock";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.PractitionerCalendarBusyBlocks
            .AnyAsync(b => b.ActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
