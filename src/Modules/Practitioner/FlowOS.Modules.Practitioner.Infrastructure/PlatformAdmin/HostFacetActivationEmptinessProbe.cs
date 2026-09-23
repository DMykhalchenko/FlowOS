// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Practitioner.Infrastructure.PlatformAdmin;

/// <summary>#6078. Keyed by <c>HostActorId</c> — any row means the person opened a host facet activation (RES-005). Confirmer ids are a raw <c>Guid</c> list, not <c>PlatformActorId</c>-typed, and out of this scan's scope.</summary>
public sealed class HostFacetActivationEmptinessProbe : IEmptinessProbe
{
    private readonly PractitionerDbContext _db;

    public HostFacetActivationEmptinessProbe(PractitionerDbContext db) => _db = db;

    public string SourceName => "Practitioner.HostFacetActivation";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.HostFacetActivations
            .AnyAsync(a => a.HostActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
