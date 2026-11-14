// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Integrations.Infrastructure.Zoom;

/// <summary>Zoom Z3 (#10375). Keyed by <c>ActorId</c> directly — any row means a host's meeting left participant events in FlowOS.</summary>
public sealed class ZoomParticipantEventEmptinessProbe : IEmptinessProbe
{
    private readonly IntegrationsDbContext _db;

    public ZoomParticipantEventEmptinessProbe(IntegrationsDbContext db) => _db = db;

    public string SourceName => "Integrations.ZoomParticipantEvent";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.ZoomParticipantEvents.AnyAsync(e => e.ActorId == actorId, cancellationToken).ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
