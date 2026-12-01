// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Memberships.Infrastructure.PlatformAdmin;

/// <summary>D52-X39 (#11551). A gift the person bought or activated, or a gift purchase they pay for that has not settled yet. All three columns are platform-actor ids. <c>ConfirmedBy</c> is left out on purpose: it is who confirmed a payment, not data of theirs.</summary>
public sealed class MembershipGiftsEmptinessProbe : IEmptinessProbe
{
    private readonly MembershipsDbContext _db;

    public MembershipGiftsEmptinessProbe(MembershipsDbContext db) => _db = db;

    public string SourceName => "Memberships.MembershipGift";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var held =
            await _db.MembershipGifts.AnyAsync(g => g.Buyer == actorId || g.ActivatedBy == actorId, cancellationToken).ConfigureAwait(false)
            || await _db.MembershipPurchases.AnyAsync(p => p.GiftBuyer == actorId, cancellationToken).ConfigureAwait(false);

        return held ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
