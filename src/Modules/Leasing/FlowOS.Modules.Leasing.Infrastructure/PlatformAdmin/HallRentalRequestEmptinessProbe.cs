// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Leasing.Infrastructure.PlatformAdmin;

/// <summary>#7337. Any <c>HallRentalRequest</c> the actor made (<c>RequesterActorId</c>), whatever its status — a request is a record
/// that person exists in, so an account that made one is not empty.</summary>
public sealed class HallRentalRequestEmptinessProbe : IEmptinessProbe
{
    private readonly LeasingDbContext _db;

    public HallRentalRequestEmptinessProbe(LeasingDbContext db) => _db = db;

    public string SourceName => "Leasing.HallRentalRequest";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.HallRentalRequests
            .AnyAsync(r => r.RequesterActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
