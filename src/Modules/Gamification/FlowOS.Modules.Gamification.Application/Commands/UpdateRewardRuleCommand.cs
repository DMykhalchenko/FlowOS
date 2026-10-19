// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Commands;

// #7397 — only the threshold, the value and the badge change. The trigger and the kind are the rule's identity (RewardRule remarks);
// to change one, deactivate and create. An edit applies to facts that arrive afterwards: what was already given keeps its snapshot.
public sealed record UpdateRewardRuleCommand(RewardOwner Owner, RewardRuleId RuleId, int Threshold, int Value, BadgeSpec? Badge);

public sealed class UpdateRewardRuleHandler
{
    private readonly IRewardRuleRepository _rules;

    public UpdateRewardRuleHandler(IRewardRuleRepository rules) => _rules = rules;

    public async Task HandleAsync(UpdateRewardRuleCommand command, CancellationToken cancellationToken)
    {
        var rule = await _rules.FindAsync(command.Owner, command.RuleId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("gamification.rule_not_found");

        rule.Update(command.Threshold, command.Value, command.Badge, DateTimeOffset.UtcNow);
        await _rules.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
