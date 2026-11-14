// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Integrations.Infrastructure.Zoom;

/// <summary>Zoom Z1 (#10373). Keyed by <c>ActorId</c> directly — any row means the person has Zoom data left in FlowOS.</summary>
public sealed class ZoomConnectionEmptinessProbe : IEmptinessProbe
{
    private readonly IntegrationsDbContext _db;

    public ZoomConnectionEmptinessProbe(IntegrationsDbContext db) => _db = db;

    public string SourceName => "Integrations.ZoomConnection";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.ZoomConnections.AnyAsync(r => r.ActorId == actorId, cancellationToken).ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
