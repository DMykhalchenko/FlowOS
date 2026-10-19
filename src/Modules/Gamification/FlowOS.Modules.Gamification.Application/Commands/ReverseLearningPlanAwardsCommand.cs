// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Application.Rewards;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Commands;

public sealed record ReverseLearningPlanAwardsCommand(TenantId? TenantId, GamificationSubject Subject, Guid EnrollmentId);

// #6571, DEC-154 item 5 — a student who withdraws from a plan gives back what the enrollment earned. The ledger stays
// append-only (docs/domain/gamification.md: «reversal uses linked transaction references instead of deleting history»):
// each entry the enrollment raised gets one negative entry whose source names it. Idempotent the way every award is — a
// reversal that already exists is skipped, so a redelivered EnrollmentWithdrawn changes nothing — and it never reverses a
// reversal or a spend. A reward already granted is not taken back: only points are.
public sealed class ReverseLearningPlanAwardsHandler
{
    private readonly IPointTransactionRepository _points;

    public ReverseLearningPlanAwardsHandler(IPointTransactionRepository points) => _points = points;

    public async Task HandleAsync(ReverseLearningPlanAwardsCommand command, CancellationToken cancellationToken)
    {
        var awards = await _points
            .GetBySourcePrefixesAsync(command.TenantId, command.Subject, LearningPlanSources.PrefixesOf(command.EnrollmentId), cancellationToken)
            .ConfigureAwait(false);

        var now = DateTimeOffset.UtcNow;
        var reversed = false;
        foreach (var award in awards.Where(a => a.Delta > 0 && !LearningPlanSources.IsReversal(a.Source)))
        {
            var source = LearningPlanSources.Reversal(award.Source);
            if (await _points.ExistsBySourceAsync(command.TenantId, command.Subject, source, cancellationToken).ConfigureAwait(false))
                continue;

            await _points.AddAsync(
                PointTransaction.Spend(command.TenantId, command.Subject, award.Delta, source, $"withdrawn:{award.Source}", now),
                cancellationToken).ConfigureAwait(false);
            reversed = true;
        }

        if (reversed)
            await _points.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
