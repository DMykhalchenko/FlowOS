// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Commands;

// #7397, DEC-248 item 1 (D20-R1). The owner is resolved by the caller from who is acting — the studio's tenant claim, or the
// teacher's own actor id — never read from a request field a user could set. Every invariant lives in RewardRule.Create.
public sealed record CreateRewardRuleCommand(
    RewardOwner Owner, RewardTrigger Trigger, int Threshold, RewardKind Kind, int Value, BadgeSpec? Badge);

public sealed class CreateRewardRuleHandler
{
    private readonly IRewardRuleRepository _rules;

    public CreateRewardRuleHandler(IRewardRuleRepository rules) => _rules = rules;

    public async Task<RewardRuleId> HandleAsync(CreateRewardRuleCommand command, CancellationToken cancellationToken)
    {
        // The cap counts the owner's ACTIVE rules (DEC-369 addendum). The rule is built first, so an invalid one is refused for its own
        // reason before it is refused for the count. A best-effort bound: two creates racing at the 19th could both pass.
        var rule = RewardRule.Create(
            command.Owner, command.Trigger, command.Threshold, command.Kind, command.Value, command.Badge, DateTimeOffset.UtcNow);

        RewardRule.EnsureRoomForAnother(await _rules.CountActiveAsync(command.Owner, cancellationToken).ConfigureAwait(false));

        await _rules.AddAsync(rule, cancellationToken).ConfigureAwait(false);
        await _rules.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return rule.Id;
    }
}
