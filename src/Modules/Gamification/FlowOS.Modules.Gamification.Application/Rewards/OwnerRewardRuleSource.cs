// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Rewards;

/// <summary>
/// What a trigger gives an owner now (#7397, DEC-248 D20-R1): the owner's own ACTIVE rules for it, and the defaults only while the
/// owner has NEVER made a rule for that trigger. «Never» counts a deactivated rule too — that is what lets an owner switch an award
/// off: if «no active rule» fell back to the default, a deactivated rule would bring the default back and nothing could be turned
/// off. A rule replaces the default for its trigger rather than adding to it, so one plan completion never earns twice.
/// </summary>
public sealed class OwnerRewardRuleSource : IRewardRuleSource
{
    private readonly IRewardRuleRepository _rules;
    private readonly DefaultRewardRuleSource _defaults;

    public OwnerRewardRuleSource(IRewardRuleRepository rules, DefaultRewardRuleSource defaults)
    {
        _rules = rules;
        _defaults = defaults;
    }

    public async Task<IReadOnlyList<ResolvedRewardRule>> GetRulesAsync(RewardOwner owner, RewardTrigger trigger, CancellationToken cancellationToken)
    {
        var made = await _rules.GetForTriggerAsync(owner, trigger, cancellationToken).ConfigureAwait(false);
        if (made.Count == 0)
            return await _defaults.GetRulesAsync(owner, trigger, cancellationToken).ConfigureAwait(false);

        return [.. made.Where(r => r.IsActive).Select(r => new ResolvedRewardRule(r.Id, r.Kind, r.Value, r.Badge, r.Threshold, r.CreatedAt))];
    }
}
