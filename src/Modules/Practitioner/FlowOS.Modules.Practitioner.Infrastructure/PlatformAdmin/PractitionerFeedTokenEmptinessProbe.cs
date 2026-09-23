// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Practitioner.Infrastructure.PlatformAdmin;

/// <summary>#6078. Keyed by <c>ActorId</c> directly — any row means the person issued a public calendar feed token.</summary>
public sealed class PractitionerFeedTokenEmptinessProbe : IEmptinessProbe
{
    private readonly PractitionerDbContext _db;

    public PractitionerFeedTokenEmptinessProbe(PractitionerDbContext db) => _db = db;

    public string SourceName => "Practitioner.PractitionerFeedToken";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.PractitionerFeedTokens
            .AnyAsync(t => t.ActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
