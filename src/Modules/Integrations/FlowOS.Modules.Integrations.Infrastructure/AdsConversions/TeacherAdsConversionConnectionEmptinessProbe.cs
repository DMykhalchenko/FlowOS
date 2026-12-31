// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Integrations.Infrastructure.AdsConversions;

/// <summary>#13976. Any row, a disconnected one included, means the person has this data left in FlowOS.</summary>
public sealed class TeacherAdsConversionConnectionEmptinessProbe(IntegrationsDbContext db) : IEmptinessProbe
{
    public string SourceName => "Integrations.TeacherAdsConversionConnection";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
        await db.TeacherAdsConversionConnections.AnyAsync(c => c.ActorId == actorId, cancellationToken).ConfigureAwait(false)
            ? ProbeAnswer.NonZero
            : ProbeAnswer.Zero;
}
