// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.Modules.Gamification.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Gamification.Infrastructure.PlatformAdmin;

/// <summary>DEC-154 item 2, DEC-137 §4. An achievement, a point entry or a reward grant naming the actor as its subject,
/// or a reward or a reward rule the actor owns as a teacher, or an attended visit the actor made or that was to the actor's own class (#7398). Kind-qualified on every read: a CRM client id or a tenant id sharing the actor's
/// Guid is not this person's row (a studio's client rows are CRM's to count, through the linked client).</summary>
public sealed class GamificationActorEmptinessProbe : IEmptinessProbe
{
    private readonly GamificationDbContext _db;

    public GamificationActorEmptinessProbe(GamificationDbContext db) => _db = db;

    public string SourceName => "Gamification.Subject";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var actor = actorId.Value;

        var held =
            await _db.Achievements
                .AnyAsync(a => a.SubjectKind == GamificationSubjectKind.PlatformActor && a.SubjectId == actor, cancellationToken)
                .ConfigureAwait(false)
            || await _db.PointTransactions
                .AnyAsync(t => t.SubjectKind == GamificationSubjectKind.PlatformActor && t.SubjectId == actor, cancellationToken)
                .ConfigureAwait(false)
            || await _db.RewardGrants
                .AnyAsync(g => g.SubjectKind == GamificationSubjectKind.PlatformActor && g.SubjectId == actor, cancellationToken)
                .ConfigureAwait(false)
            || await _db.Rewards
                .AnyAsync(r => r.OwnerKind == RewardOwnerKind.Practitioner && r.OwnerId == actor, cancellationToken)
                .ConfigureAwait(false)
            || await _db.RewardRules
                .AnyAsync(r => r.OwnerKind == RewardOwnerKind.Practitioner && r.OwnerId == actor, cancellationToken)
                .ConfigureAwait(false)
            || await _db.AttendedVisits
                .AnyAsync(v => (v.SubjectKind == GamificationSubjectKind.PlatformActor && v.SubjectId == actor)
                    || (v.OwnerKind == RewardOwnerKind.Practitioner && v.OwnerId == actor), cancellationToken)
                .ConfigureAwait(false);

        return held ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
