// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Commands;

public sealed record MoveGamificationOnClientsMergedCommand(TenantId TenantId, Guid SurvivorClientId, Guid RetiredClientId);

public sealed record MoveGamificationOnClientsMergedResult(int Moved, int Skipped);

// #7486 / DEC-277 item 5 — this module's step of the host's merge of two clients: the points, achievements, reward grants and attended visits the retired client earned
// follow the person onto the survivor. The owner's rule (20.11): nothing earned is taken away and no second ledger is kept, and an award with the SAME key (the same
// achievement type, the same points or grant source, the same visit) is not doubled — the survivor's wins, as in the account merge, and the retired one stays on the tombstone.
//
// It must run BEFORE the learning-plan step withdraws a duplicate enrolment: that withdrawal raises EnrollmentWithdrawn, whose consumer gives back the points of the enrolment
// under the subject the event names — the retired client — so points already moved are not found there, and the person keeps them.
// Re-runnable: it reads the retired client's rows fresh; a skipped row is read again and skipped again.
public sealed class MoveGamificationOnClientsMergedHandler
{
    private readonly IGamificationClientMergeStore _store;
    private readonly IAchievementRepository _achievements;
    private readonly IPointTransactionRepository _points;
    private readonly IRewardGrantRepository _grants;
    private readonly IAttendedVisitRepository _visits;

    public MoveGamificationOnClientsMergedHandler(
        IGamificationClientMergeStore store,
        IAchievementRepository achievements,
        IPointTransactionRepository points,
        IRewardGrantRepository grants,
        IAttendedVisitRepository visits)
    {
        _store = store;
        _achievements = achievements;
        _points = points;
        _grants = grants;
        _visits = visits;
    }

    public async Task<MoveGamificationOnClientsMergedResult> HandleAsync(MoveGamificationOnClientsMergedCommand command, CancellationToken cancellationToken)
    {
        var tenant = command.TenantId;
        var survivorSubject = GamificationSubject.OfClient(command.SurvivorClientId);
        var moved = 0;
        var skipped = 0;

        foreach (var achievement in await _store.GetAchievementsOfClientAsync(tenant, command.RetiredClientId, cancellationToken).ConfigureAwait(false))
        {
            if (await _achievements.FindAsync(tenant, survivorSubject, achievement.Type, cancellationToken).ConfigureAwait(false) is not null)
                skipped++;
            else if (achievement.MoveClientOnMerge(command.RetiredClientId, command.SurvivorClientId))
                moved++;
        }

        foreach (var entry in await _store.GetPointsOfClientAsync(tenant, command.RetiredClientId, cancellationToken).ConfigureAwait(false))
        {
            if (await _points.ExistsBySourceAsync(tenant, survivorSubject, entry.Source, cancellationToken).ConfigureAwait(false))
                skipped++;
            else if (entry.MoveClientOnMerge(command.RetiredClientId, command.SurvivorClientId))
                moved++;
        }

        foreach (var grant in await _store.GetGrantsOfClientAsync(tenant, command.RetiredClientId, cancellationToken).ConfigureAwait(false))
        {
            if (await _grants.ExistsBySourceAsync(tenant, survivorSubject, grant.Source, cancellationToken).ConfigureAwait(false))
                skipped++;
            else if (grant.MoveClientOnMerge(command.RetiredClientId, command.SurvivorClientId))
                moved++;
        }

        foreach (var visit in await _store.GetVisitsOfClientAsync(tenant, command.RetiredClientId, cancellationToken).ConfigureAwait(false))
        {
            if (await _visits.ExistsBySourceAsync(tenant, survivorSubject, AttendedVisit.SourceOf(visit.OccurrenceId, survivorSubject), cancellationToken).ConfigureAwait(false))
                skipped++;
            else if (visit.MoveClientOnMerge(command.RetiredClientId, command.SurvivorClientId))
                moved++;
        }

        if (moved > 0)
            await _store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new MoveGamificationOnClientsMergedResult(moved, skipped);
    }
}
