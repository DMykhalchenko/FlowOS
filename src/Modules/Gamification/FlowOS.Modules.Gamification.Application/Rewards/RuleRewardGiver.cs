// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Rewards;

/// <summary>
/// Gives what one resolved rule gives, under a source that is already the award's whole key (#7397, DEC-369 item 7). Shared by every
/// trigger's consumer so a kind is fulfilled the same way whatever fired it: points to the ledger, a badge as a rule grant, a free class as a
/// rule grant whose event Memberships answers (#7400), and a discount — stored as a rule, fulfilled by nothing yet (<c>RewardRule.IsFulfilled</c>) — nothing.
/// </summary>
public sealed class RuleRewardGiver
{
    private readonly AwardPointsHandler _points;
    private readonly GrantRuleBadgeHandler _badges;
    private readonly GrantRuleFreeClassHandler _freeClasses;

    public RuleRewardGiver(AwardPointsHandler points, GrantRuleBadgeHandler badges, GrantRuleFreeClassHandler freeClasses)
    {
        _points = points;
        _badges = badges;
        _freeClasses = freeClasses;
    }

    public async Task GiveAsync(
        TenantId? tenantId, GamificationSubject subject, ResolvedRewardRule rule, string source, string reason, CancellationToken cancellationToken)
    {
        switch (rule.Kind)
        {
            case RewardKind.Points:
                await _points.HandleAsync(new AwardPointsCommand(tenantId, subject, rule.Value, source, reason), cancellationToken).ConfigureAwait(false);
                break;
            case RewardKind.Badge when rule.RuleId is { } ruleId && rule.Badge is { } badge:
                await _badges.HandleAsync(new GrantRuleBadgeCommand(tenantId, subject, ruleId, badge, source), cancellationToken).ConfigureAwait(false);
                break;
            // A studio's client only: a teacher without a studio gives no free class (DEC-248 item 6), and the rule cannot be made for one.
            case RewardKind.FreeClass when tenantId is { } tenant && rule.RuleId is { } freeRuleId && subject.Kind == GamificationSubjectKind.Client:
                await _freeClasses.HandleAsync(new GrantRuleFreeClassCommand(tenant, subject, freeRuleId, rule.Value, source), cancellationToken).ConfigureAwait(false);
                break;
        }
    }
}
