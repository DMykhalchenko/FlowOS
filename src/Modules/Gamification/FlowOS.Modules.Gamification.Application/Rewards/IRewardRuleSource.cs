// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Rewards;

// DEC-248 items 1–2 (D20-R1, D20-R2) — what the owner of a learning plan rewards. Only the triggers of a plan are here: the
// attendance and streak triggers belong to the consumers that read those facts.
public enum RewardTrigger
{
    Enrolled,
    StepCompleted,
    PlanCompleted,
}

/// <summary>One thing a trigger earns: a number of points.</summary>
public sealed record PointsRule(RewardTrigger Trigger, int Points);

/// <summary>
/// The seam between «something happened» and «what it earns» (#6571). Awards are decided by the owner's rules
/// (DEC-248 D20-R1), not by constants in the consumer, so every consumer asks this instead of knowing a number.
/// Until the owner can configure rules (#7397) the only implementation is <see cref="DefaultRewardRuleSource"/>; #7397
/// replaces it with one that reads the owner's own rules, and no consumer changes.
/// </summary>
public interface IRewardRuleSource
{
    Task<IReadOnlyList<PointsRule>> GetPointsRulesAsync(RewardOwner owner, RewardTrigger trigger, CancellationToken cancellationToken);
}
