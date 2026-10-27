// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Commands;

public sealed record GrantRuleBadgeCommand(
    TenantId? TenantId, GamificationSubject Subject, RewardRuleId RuleId, BadgeSpec Badge, string Source);

// #7397 — a badge given because an owner's rule fired. Idempotent on (tenant, subject, source) the way every award is, so a redelivered
// event gives it once; the source carries the rule's id (LearningPlanSources.ForRule), which makes it per (rule, subject, fact).
public sealed class GrantRuleBadgeHandler
{
    private readonly IRewardGrantRepository _grants;

    public GrantRuleBadgeHandler(IRewardGrantRepository grants) => _grants = grants;

    public Task HandleAsync(GrantRuleBadgeCommand command, CancellationToken cancellationToken)
        => GamificationConflict.RunAsync(async () =>
        {
            if (await _grants.ExistsBySourceAsync(command.TenantId, command.Subject, command.Source, cancellationToken).ConfigureAwait(false))
                return;

            await _grants.AddAsync(
                RewardGrant.GrantBadgeFromRule(command.TenantId, command.Subject, command.RuleId, command.Badge, command.Source, DateTimeOffset.UtcNow),
                cancellationToken).ConfigureAwait(false);
            await _grants.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        });
}
