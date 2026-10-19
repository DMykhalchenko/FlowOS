// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Commands;

// #7397 — switching a rule off. It is never deleted: the awards it made keep naming it, and the owner source counts a deactivated
// rule as «the owner made one», so the default does not come back (OwnerRewardRuleSource). Idempotent.
public sealed record DeactivateRewardRuleCommand(RewardOwner Owner, RewardRuleId RuleId);

public sealed class DeactivateRewardRuleHandler
{
    private readonly IRewardRuleRepository _rules;

    public DeactivateRewardRuleHandler(IRewardRuleRepository rules) => _rules = rules;

    public async Task HandleAsync(DeactivateRewardRuleCommand command, CancellationToken cancellationToken)
    {
        var rule = await _rules.FindAsync(command.Owner, command.RuleId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("gamification.rule_not_found");

        rule.Deactivate(DateTimeOffset.UtcNow);
        await _rules.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
