// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Scheduling.Infrastructure.PlatformAdmin;

/// <summary>#7422. Any <c>SlotHostingRequest</c> the actor sent (<c>RequesterActorId</c>), whatever its status — a
/// request is a record that person exists in, so an account that made one is not empty. Mirrors
/// HallRentalRequestEmptinessProbe, the same request-to-a-foreign-studio shape.</summary>
public sealed class SlotHostingRequestEmptinessProbe : IEmptinessProbe
{
    private readonly SchedulingDbContext _db;

    public SlotHostingRequestEmptinessProbe(SchedulingDbContext db) => _db = db;

    public string SourceName => "Scheduling.SlotHostingRequest";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.SlotHostingRequests
            .AnyAsync(r => r.RequesterActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
