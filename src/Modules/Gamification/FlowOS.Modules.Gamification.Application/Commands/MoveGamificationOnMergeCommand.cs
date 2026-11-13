// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Commands;

public sealed record MoveGamificationOnMergeCommand(Guid SurvivorAccountId, Guid RetiredAccountId);

// DEC-137 §4/§6, DEC-154 item 2 — this module's step of the orchestrated account merge. DEC-137's merge
// exemption for Gamification was justified by the module holding no person reference; a PlatformActor subject
// and a Practitioner reward owner are exactly that, so the exemption ends here. Idempotent the way
// MoveLearningPathsOnMergeHandler is: the retired actor's rows are read fresh on every call, so a redelivered
// PlatformAccountsMerged finds nothing left and no-ops. A client subject or a studio owner is never read:
// a CRM ClientId or a TenantId sharing the retired Guid is not that person (ADR-0019).
public sealed class MoveGamificationOnMergeHandler
{
    private readonly IAchievementRepository _achievements;
    private readonly IPointTransactionRepository _points;
    private readonly IRewardGrantRepository _grants;
    private readonly IRewardRepository _rewards;
    private readonly IRewardRuleRepository _ruleRepository;
    private readonly IAttendedVisitRepository _visits;

    public MoveGamificationOnMergeHandler(
        IAchievementRepository achievements,
        IPointTransactionRepository points,
        IRewardGrantRepository grants,
        IRewardRepository rewards,
        IRewardRuleRepository ruleRepository,
        IAttendedVisitRepository visits)
    {
        _achievements = achievements;
        _points = points;
        _grants = grants;
        _rewards = rewards;
        _ruleRepository = ruleRepository;
        _visits = visits;
    }

    public async Task HandleAsync(MoveGamificationOnMergeCommand command, CancellationToken cancellationToken)
    {
        var retired = PlatformActorId.From(command.RetiredAccountId);
        var survivor = PlatformActorId.From(command.SurvivorAccountId);
        var survivorSubject = GamificationSubject.OfActor(survivor);

        // A row the survivor already has under the same unique key is skipped, not refused (DEC-137 §6,
        // re-runnable): it keeps the retired id, the same trade Booking and LearningPaths make. Skipping one
        // row never refuses the rest.
        foreach (var achievement in await _achievements.GetHeldByActorAsync(retired, cancellationToken).ConfigureAwait(false))
        {
            if (await _achievements.FindAsync(null, survivorSubject, achievement.Type, cancellationToken).ConfigureAwait(false) is not null)
                continue;
            achievement.MoveSubjectOnMerge(retired, survivor);
        }

        foreach (var entry in await _points.GetHeldByActorAsync(retired, cancellationToken).ConfigureAwait(false))
        {
            if (await _points.ExistsBySourceAsync(null, survivorSubject, entry.Source, cancellationToken).ConfigureAwait(false))
                continue;
            entry.MoveSubjectOnMerge(retired, survivor);
        }

        foreach (var grant in await _grants.GetHeldByActorAsync(retired, cancellationToken).ConfigureAwait(false))
        {
            if (await _grants.ExistsBySourceAsync(null, survivorSubject, grant.Source, cancellationToken).ConfigureAwait(false))
                continue;
            grant.MoveSubjectOnMerge(retired, survivor);
        }

        // #7398 — a visit is keyed like an award (tenant, subject, source), so the survivor's own visit to the same class wins.
        foreach (var visit in await _visits.GetHeldByActorAsync(retired, cancellationToken).ConfigureAwait(false))
        {
            if (await _visits.ExistsBySourceAsync(null, survivorSubject, AttendedVisit.SourceOf(visit.OccurrenceId, survivorSubject), cancellationToken).ConfigureAwait(false))
                continue;
            visit.MoveSubjectOnMerge(retired, survivor);
        }

        foreach (var visit in await _visits.GetOwnedByActorAsync(retired, cancellationToken).ConfigureAwait(false))
            visit.MoveOwnerOnMerge(retired, survivor);

        // A reward has no unique key over its owner: nothing to collide with. Neither has a rule (#7397).
        foreach (var reward in await _rewards.GetOwnedByActorAsync(retired, cancellationToken).ConfigureAwait(false))
            reward.MoveOwnerOnMerge(retired, survivor);

        foreach (var rule in await _ruleRepository.GetOwnedByActorAsync(retired, cancellationToken).ConfigureAwait(false))
            rule.MoveOwnerOnMerge(retired, survivor);

        await _achievements.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
