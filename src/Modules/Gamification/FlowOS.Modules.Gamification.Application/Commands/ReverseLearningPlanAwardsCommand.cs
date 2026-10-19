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
// reversal or a spend.
//
// #7397 — a badge an owner's rule gave for that enrollment is revoked the same way: kept as the record, marked revoked, once. Only
// what the enrollment's own sources name is touched, so this is where «reversed on withdrawal where the rule is plan-based» is held.
// An issued membership or coupon would never be clawed back; no such fulfilment exists yet, and when one does it stays out of here.
public sealed class ReverseLearningPlanAwardsHandler
{
    private readonly IPointTransactionRepository _points;
    private readonly IRewardGrantRepository _grants;

    public ReverseLearningPlanAwardsHandler(IPointTransactionRepository points, IRewardGrantRepository grants)
    {
        _points = points;
        _grants = grants;
    }

    public async Task HandleAsync(ReverseLearningPlanAwardsCommand command, CancellationToken cancellationToken)
    {
        var prefixes = LearningPlanSources.PrefixesOf(command.EnrollmentId);
        var awards = await _points
            .GetBySourcePrefixesAsync(command.TenantId, command.Subject, prefixes, cancellationToken)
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

        var badges = await _grants
            .GetBySourcePrefixesAsync(command.TenantId, command.Subject, prefixes, cancellationToken)
            .ConfigureAwait(false);

        var revoked = false;
        foreach (var grant in badges.Where(g => g.RuleId is not null && !g.IsRevoked))
        {
            grant.Revoke(now);
            revoked = true;
        }

        // Both repositories sit on the module's one DbContext, so the first save commits the reversals and the revocations together —
        // a withdrawal is not left half applied. The second is then a no-op; it stays so this handler does not depend on that.
        if (reversed || revoked)
            await _points.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        if (revoked)
            await _grants.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
