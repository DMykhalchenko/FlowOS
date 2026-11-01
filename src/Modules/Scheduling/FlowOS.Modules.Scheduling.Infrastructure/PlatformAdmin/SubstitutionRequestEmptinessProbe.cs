// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Scheduling.Infrastructure.PlatformAdmin;

/// <summary>#7427. Any <c>SubstitutionRequest</c> the actor was asked (<c>RequestedActorId</c>) or sent (<c>RequestedByActorId</c>), whatever its status — a
/// request is a record that person exists in, so an account that took part in one is not empty. Mirrors SlotHostingRequestEmptinessProbe.</summary>
public sealed class SubstitutionRequestEmptinessProbe : IEmptinessProbe
{
    private readonly SchedulingDbContext _db;

    public SubstitutionRequestEmptinessProbe(SchedulingDbContext db) => _db = db;

    public string SourceName => "Scheduling.SubstitutionRequest";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.SubstitutionRequests
            .AnyAsync(r => r.RequestedActorId == actorId || r.RequestedByActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
