// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Practitioner.Infrastructure.PlatformAdmin;

/// <summary>#6078. Keyed by <c>PractitionerActorId</c> — any row means the person has (or had) a collaboration with a studio.</summary>
public sealed class StudioCollaborationEmptinessProbe : IEmptinessProbe
{
    private readonly PractitionerDbContext _db;

    public StudioCollaborationEmptinessProbe(PractitionerDbContext db) => _db = db;

    public string SourceName => "Practitioner.StudioCollaboration";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.StudioCollaborations
            .AnyAsync(c => c.PractitionerActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
