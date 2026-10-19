// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Rewards;

/// <summary>
/// The rules every owner has until they make their own for a trigger (DEC-248 D20-R1; #7397). Code, not rows: a default is the
/// same for every owner and a change to it is a deploy, not a backfill of every studio and every teacher. The numbers are the ones
/// the LearningPaths consumers already awarded (#6533), kept as they were so that moving the decision behind
/// <see cref="IRewardRuleSource"/> changed no award. They are the same for a studio and for a teacher with no studio.
/// </summary>
public sealed class DefaultRewardRuleSource : IRewardRuleSource
{
    public const int EnrolledPoints = 10;
    public const int StepCompletedPoints = 5;
    public const int PlanCompletedPoints = 50;

    public Task<IReadOnlyList<ResolvedRewardRule>> GetRulesAsync(RewardOwner owner, RewardTrigger trigger, CancellationToken cancellationToken)
    {
        IReadOnlyList<ResolvedRewardRule> rules = trigger switch
        {
            RewardTrigger.Enrolled => [Points(EnrolledPoints)],
            RewardTrigger.StepCompleted => [Points(StepCompletedPoints)],
            RewardTrigger.PlanCompleted => [Points(PlanCompletedPoints)],
            _ => [],
        };

        return Task.FromResult(rules);
    }

    private static ResolvedRewardRule Points(int points) => new(null, RewardKind.Points, points, null);
}
