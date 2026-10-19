// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Queries;

public sealed record GetOwnerRewardRulesQuery(RewardOwner Owner, bool IncludeInactive);

// #7397 — an owner reads their own rules and nobody else's: the owner is part of the question, never a filter applied after.
public sealed class GetOwnerRewardRulesQueryHandler
{
    private readonly IRewardRuleRepository _rules;

    public GetOwnerRewardRulesQueryHandler(IRewardRuleRepository rules) => _rules = rules;

    public async Task<IReadOnlyList<RewardRuleDto>> HandleAsync(GetOwnerRewardRulesQuery query, CancellationToken cancellationToken)
    {
        var rules = await _rules.GetByOwnerAsync(query.Owner, query.IncludeInactive, cancellationToken).ConfigureAwait(false);
        return [.. rules.Select(RewardRuleDto.From)];
    }
}
