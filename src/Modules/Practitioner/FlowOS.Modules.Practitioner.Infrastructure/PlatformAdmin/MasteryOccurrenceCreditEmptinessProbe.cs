// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Practitioner.Infrastructure.PlatformAdmin;

/// <summary>#6078. Keyed by <c>ActorId</c> directly — any row means an occurrence has already been credited to the person's mastery.</summary>
public sealed class MasteryOccurrenceCreditEmptinessProbe : IEmptinessProbe
{
    private readonly PractitionerDbContext _db;

    public MasteryOccurrenceCreditEmptinessProbe(PractitionerDbContext db) => _db = db;

    public string SourceName => "Practitioner.MasteryOccurrenceCredit";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.MasteryOccurrenceCredits
            .AnyAsync(c => c.ActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
