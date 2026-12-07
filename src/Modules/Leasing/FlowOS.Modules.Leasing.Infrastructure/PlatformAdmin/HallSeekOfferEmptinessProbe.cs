// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Leasing.Infrastructure.PlatformAdmin;

/// <summary>#12320. Any <c>HallSeekOffer</c> a host made to this actor's request, whatever its status — an offer names the teacher it answers, so an
/// account that was offered a hall is not empty.</summary>
public sealed class HallSeekOfferEmptinessProbe : IEmptinessProbe
{
    private readonly LeasingDbContext _db;

    public HallSeekOfferEmptinessProbe(LeasingDbContext db) => _db = db;

    public string SourceName => "Leasing.HallSeekOffer";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.HallSeekOffers
            .AnyAsync(o => o.TeacherActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
