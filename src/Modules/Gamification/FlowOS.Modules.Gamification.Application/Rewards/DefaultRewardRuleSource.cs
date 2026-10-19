// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Rewards;

/// <summary>
/// The rules every owner has until they configure their own (DEC-248 D20-R1; #7397 replaces this with a source that reads
/// the owner's rules). The numbers are the ones the LearningPaths consumers already awarded (#6533), kept as they were so
/// that moving the decision behind <see cref="IRewardRuleSource"/> changes no award. They are the same for a studio and for a
/// teacher with no studio.
/// </summary>
public sealed class DefaultRewardRuleSource : IRewardRuleSource
{
    public const int EnrolledPoints = 10;
    public const int StepCompletedPoints = 5;
    public const int PlanCompletedPoints = 50;

    public Task<IReadOnlyList<PointsRule>> GetPointsRulesAsync(RewardOwner owner, RewardTrigger trigger, CancellationToken cancellationToken)
    {
        IReadOnlyList<PointsRule> rules = trigger switch
        {
            RewardTrigger.Enrolled => [new PointsRule(trigger, EnrolledPoints)],
            RewardTrigger.StepCompleted => [new PointsRule(trigger, StepCompletedPoints)],
            RewardTrigger.PlanCompleted => [new PointsRule(trigger, PlanCompletedPoints)],
            _ => [],
        };

        return Task.FromResult(rules);
    }
}
