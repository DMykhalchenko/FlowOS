// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Rewards;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Commands;

// #6571, DEC-154 item 5, DEC-248 item 1 — what a learning plan's trigger earns, as decided by the plan owner's rules. The
// subject is a CRM client of a studio's plan (a tenant is present) or a platform actor on a teacher's plan (none).
public sealed record AwardForLearningPlanCommand(
    TenantId? TenantId,
    RewardOwner PlanOwner,
    GamificationSubject Subject,
    RewardTrigger Trigger,
    string Source,
    string Reason);

public sealed class AwardForLearningPlanHandler
{
    private readonly IRewardRuleSource _rules;
    private readonly AwardPointsHandler _award;

    public AwardForLearningPlanHandler(IRewardRuleSource rules, AwardPointsHandler award)
    {
        _rules = rules;
        _award = award;
    }

    public async Task HandleAsync(AwardForLearningPlanCommand command, CancellationToken cancellationToken)
    {
        var rules = await _rules.GetPointsRulesAsync(command.PlanOwner, command.Trigger, cancellationToken).ConfigureAwait(false);

        // The first rule keeps the plain source, so an award already recorded under it stays idempotent when a message is
        // redelivered; a further rule on the same trigger is its own entry (a source is unique per subject).
        for (var i = 0; i < rules.Count; i++)
        {
            var source = i == 0 ? command.Source : $"{command.Source}#{i}";
            await _award.HandleAsync(
                new AwardPointsCommand(command.TenantId, command.Subject, rules[i].Points, source, command.Reason),
                cancellationToken).ConfigureAwait(false);
        }
    }
}
