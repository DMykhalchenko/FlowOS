// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Memberships.Infrastructure.PlatformAdmin;

/// <summary>DEC-417 (#9266). A package plan the actor sells as a teacher, or a package the actor holds as a student, or one sold
/// in the actor's name. Both columns are platform-actor ids, so no studio's row (which has a tenant and a CRM client, never an
/// actor id) can answer for this person.</summary>
public sealed class TeacherMembershipsEmptinessProbe : IEmptinessProbe
{
    private readonly MembershipsDbContext _db;

    public TeacherMembershipsEmptinessProbe(MembershipsDbContext db) => _db = db;

    public string SourceName => "Memberships.TeacherMembership";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var held =
            await _db.TeacherMembershipPlans.AnyAsync(p => p.ActorId == actorId, cancellationToken).ConfigureAwait(false)
            || await _db.TeacherMemberships
                .AnyAsync(m => m.ActorId == actorId || m.StudentId == actorId, cancellationToken)
                .ConfigureAwait(false)
            || await _db.TeacherMembershipSales   // #12666 — a sale awaiting payment is the person's data too
                .AnyAsync(x => x.ActorId == actorId || x.StudentId == actorId, cancellationToken)
                .ConfigureAwait(false)
            || await _db.TeacherGiftOrders   // #12603 — a gift order the person placed or received
                .AnyAsync(o => o.ActorId == actorId || o.Buyer == actorId, cancellationToken)
                .ConfigureAwait(false)
            || await _db.TeacherMembershipGifts   // #12603 — a gift of the person's plan, or one they bought or activated
                .AnyAsync(g => g.ActorId == actorId || g.Buyer == actorId || g.ActivatedBy == actorId, cancellationToken)
                .ConfigureAwait(false);

        return held ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
