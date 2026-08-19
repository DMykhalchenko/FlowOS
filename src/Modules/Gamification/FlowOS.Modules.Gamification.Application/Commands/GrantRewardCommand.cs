// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Commands;

public sealed record GrantRewardCommand(
    TenantId TenantId,
    AchievementClientId ClientId,
    RewardId RewardId,
    string Source);

public sealed class GrantRewardHandler
{
    private readonly IRewardRepository _rewards;
    private readonly IRewardGrantRepository _grants;
    private readonly IPointTransactionRepository _points;

    public GrantRewardHandler(IRewardRepository rewards, IRewardGrantRepository grants, IPointTransactionRepository points)
    {
        _rewards = rewards; _grants = grants; _points = points;
    }

    public async Task HandleAsync(GrantRewardCommand command, CancellationToken cancellationToken)
    {
        // Idempotent per source.
        if (await _grants.ExistsBySourceAsync(command.TenantId, command.Source, cancellationToken).ConfigureAwait(false))
            return;

        var reward = await _rewards.FindAsync(command.TenantId, command.RewardId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("gamification.reward_not_available");
        reward.EnsureAvailable();

        var balance = await _points.GetBalanceAsync(command.TenantId, command.ClientId, cancellationToken).ConfigureAwait(false);
        if (balance < reward.PointCost)
            throw new InvalidOperationException("gamification.insufficient_points");

        var now = DateTimeOffset.UtcNow;
        var grant = RewardGrant.Grant(command.TenantId, command.ClientId, command.RewardId, reward.PointCost, command.Source, now);
        var spend = PointTransaction.Spend(command.TenantId, command.ClientId, reward.PointCost, command.Source, $"reward:{command.RewardId.Value}", now);

        await _grants.AddAsync(grant, cancellationToken).ConfigureAwait(false);
        await _points.AddAsync(spend, cancellationToken).ConfigureAwait(false);
        await _grants.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
