// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Rewards;

/// <summary>
/// One thing a trigger gives, as it applies to a given owner now. <see cref="RuleId"/> is null for a default rule — code, not a
/// stored row — and then the award keeps the plain source it always had; a stored rule keys its award by its own id.
/// <see cref="Badge"/> is set iff <see cref="Kind"/> is a badge. <see cref="Threshold"/> is how many times the trigger must happen
/// before the rule fires: always 1 for the triggers evaluated today (a plan is completed once), and the number a counting evaluator
/// (attendances, a streak) must honour — it travels here so that evaluator cannot resolve a rule and forget it. <see cref="CountsFrom"/> is
/// when a stored rule was created: a counting trigger counts only what happened from then on (DEC-369 addendum A); null for a default rule.
/// </summary>
public sealed record ResolvedRewardRule(
    RewardRuleId? RuleId, RewardKind Kind, int Value, BadgeSpec? Badge, int Threshold = 1, DateTimeOffset? CountsFrom = null);

/// <summary>
/// The seam between «something happened» and «what it gives» (#6571). Awards are decided by the owner's rules (DEC-248 D20-R1),
/// not by constants in the consumer, so every consumer asks this instead of knowing a number. Since #7397 the implementation is
/// <see cref="OwnerRewardRuleSource"/>: the owner's own active rules, with <see cref="DefaultRewardRuleSource"/> standing in for an
/// owner who has never made one for the trigger. No consumer changed when it was swapped in.
/// </summary>
public interface IRewardRuleSource
{
    Task<IReadOnlyList<ResolvedRewardRule>> GetRulesAsync(RewardOwner owner, RewardTrigger trigger, CancellationToken cancellationToken);
}
