// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Queries;

public sealed record CountOwnerRewardsIssuedQuery(RewardOwner Owner, DateTimeOffset From, DateTimeOffset To);

// «Видано за жовтень · N» of the board RewardRules: what the owner's own rules gave in a window, never another owner's.
public sealed class CountOwnerRewardsIssuedQueryHandler
{
    private readonly IRewardRuleRepository _rules;

    public CountOwnerRewardsIssuedQueryHandler(IRewardRuleRepository rules) => _rules = rules;

    public Task<int> HandleAsync(CountOwnerRewardsIssuedQuery query, CancellationToken cancellationToken)
        => _rules.CountIssuedAsync(query.Owner, query.From, query.To, cancellationToken);
}
