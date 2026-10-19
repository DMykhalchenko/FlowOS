// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Rewards;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Commands;

// #6571, DEC-154 item 5, DEC-248 item 1 — what a learning plan's trigger gives, as decided by the plan owner's rules. The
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
    private readonly AwardPointsHandler _points;
    private readonly GrantRuleBadgeHandler _badges;

    public AwardForLearningPlanHandler(IRewardRuleSource rules, AwardPointsHandler points, GrantRuleBadgeHandler badges)
    {
        _rules = rules;
        _points = points;
        _badges = badges;
    }

    public async Task HandleAsync(AwardForLearningPlanCommand command, CancellationToken cancellationToken)
    {
        EnsureSubjectBelongsToOwner(command.PlanOwner, command.Subject);

        var rules = await _rules.GetRulesAsync(command.PlanOwner, command.Trigger, cancellationToken).ConfigureAwait(false);

        foreach (var rule in rules)
        {
            // A stored rule keys its award by its own id; a default keeps the plain source it always had, so an award already
            // recorded under it stays idempotent when a message is redelivered (LearningPlanSources.ForRule).
            var source = rule.RuleId is { } ruleId ? LearningPlanSources.ForRule(command.Source, ruleId) : command.Source;

            switch (rule.Kind)
            {
                case RewardKind.Points:
                    await _points.HandleAsync(
                        new AwardPointsCommand(command.TenantId, command.Subject, rule.Value, source, command.Reason),
                        cancellationToken).ConfigureAwait(false);
                    break;
                case RewardKind.Badge when rule.RuleId is { } badgeRuleId && rule.Badge is { } badge:
                    await _badges.HandleAsync(
                        new GrantRuleBadgeCommand(command.TenantId, command.Subject, badgeRuleId, badge, source),
                        cancellationToken).ConfigureAwait(false);
                    break;
                    // A free class and a discount are stored as rules but have no fulfilment yet (RewardRule.IsFulfilled): they give nothing.
            }
        }
    }

    // A studio's plan is attended by that studio's CRM clients and a teacher's by platform actors (DEC-154 items 1–2). A rule is the
    // owner's, so a subject of the other shape is a wiring mistake and awarding it would write a row no one can read back.
    private static void EnsureSubjectBelongsToOwner(RewardOwner owner, GamificationSubject subject)
    {
        var belongs = owner.Kind switch
        {
            RewardOwnerKind.Studio => subject.Kind == GamificationSubjectKind.Client,
            RewardOwnerKind.Practitioner => subject.Kind == GamificationSubjectKind.PlatformActor,
            _ => false,
        };

        if (!belongs)
            throw new InvalidOperationException("gamification.rule_subject_owner_mismatch");
    }
}
