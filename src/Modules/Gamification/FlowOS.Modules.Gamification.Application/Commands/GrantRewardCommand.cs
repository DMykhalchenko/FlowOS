// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Commands;

public sealed record GrantRewardCommand(
    TenantId? TenantId,
    GamificationSubject Subject,
    RewardId RewardId,
    string Source);

public sealed class GrantRewardHandler
{
    private readonly IRewardRepository _rewards;
    private readonly IRewardGrantRepository _grants;
    private readonly IPointTransactionRepository _points;
    private readonly IReadOnlyList<IPractitionerStudentFact> _studentFacts;

    public GrantRewardHandler(
        IRewardRepository rewards,
        IRewardGrantRepository grants,
        IPointTransactionRepository points,
        IEnumerable<IPractitionerStudentFact> studentFacts)
    {
        _rewards = rewards; _grants = grants; _points = points; _studentFacts = [.. studentFacts];
    }

    public Task HandleAsync(GrantRewardCommand command, CancellationToken cancellationToken)
        => GamificationConflict.RunAsync(async () =>
        {
            // Idempotent per source and subject.
            if (await _grants.ExistsBySourceAsync(command.TenantId, command.Subject, command.Source, cancellationToken).ConfigureAwait(false))
                return;

            // A reward is found in the subject's own tenant scope: a studio's reward for its clients, a teacher's
            // (no tenant) for platform actors. Anything else is «not available», not «forbidden» — it does not leak.
            var reward = await _rewards.FindAsync(command.TenantId, command.RewardId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("gamification.reward_not_available");

            reward.EnsureAvailable();

            // #10290 (DEC-248 R4) — a teacher's reward is only for the teacher's own students. A platform actor has one ledger across every
            // teacher (DEC-154), so the tenant scope above cannot tell two teachers apart. Refused as «not available», like another studio's.
            if (reward.OwnerKind == RewardOwnerKind.Practitioner
                && !await IsStudentAsync(new PlatformActorId(reward.OwnerId), command.Subject, cancellationToken).ConfigureAwait(false))
                throw new InvalidOperationException("gamification.reward_not_available");

            var balance = await _points.GetBalanceAsync(command.TenantId, command.Subject, cancellationToken).ConfigureAwait(false);
            if (balance < reward.PointCost)
                throw new InvalidOperationException("gamification.insufficient_points");

            var now = DateTimeOffset.UtcNow;
            var grant = RewardGrant.Grant(command.TenantId, command.Subject, command.RewardId, reward.PointCost, command.Source, now);

            await _grants.AddAsync(grant, cancellationToken).ConfigureAwait(false);

            // #8059 — a reward priced at 0 (a badge, DEC-248 D20-R3) costs nothing: the grant is the whole fact, and Spend refuses a non-positive amount.
            if (reward.PointCost > 0)
            {
                var spend = PointTransaction.Spend(command.TenantId, command.Subject, reward.PointCost, command.Source, $"reward:{command.RewardId.Value}", now);
                await _points.AddAsync(spend, cancellationToken).ConfigureAwait(false);
            }

            await _grants.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        });

    // Fails closed: with no fact registered, nobody is anyone's student.
    private async Task<bool> IsStudentAsync(PlatformActorId practitioner, GamificationSubject subject, CancellationToken cancellationToken)
    {
        if (subject.Kind != GamificationSubjectKind.PlatformActor)
            return false;

        var student = new PlatformActorId(subject.Id);
        foreach (var fact in _studentFacts)
        {
            if (await fact.HoldsAsync(practitioner, student, cancellationToken).ConfigureAwait(false))
                return true;
        }

        return false;
    }
}
