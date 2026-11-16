// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Commands;

public sealed record GrantRuleFreeClassCommand(
    TenantId TenantId, GamificationSubject Subject, RewardRuleId RuleId, int Visits, string Source);

// #7400 — a free class given because a studio's rule fired. Idempotent on (tenant, subject, source) like every award, so a redelivered trigger
// gives it once; the membership is made from the event it raises.
public sealed class GrantRuleFreeClassHandler
{
    private readonly IRewardGrantRepository _grants;

    private readonly TimeProvider _clock;

    public GrantRuleFreeClassHandler(IRewardGrantRepository grants, TimeProvider? clock = null)
    {
        _grants = grants;
        _clock = clock ?? TimeProvider.System;
    }

    public Task HandleAsync(GrantRuleFreeClassCommand command, CancellationToken cancellationToken)
        => GamificationConflict.RunAsync(async () =>
        {
            if (await _grants.ExistsBySourceAsync(command.TenantId, command.Subject, command.Source, cancellationToken).ConfigureAwait(false))
                return;

            await _grants.AddAsync(
                RewardGrant.GrantFreeClassFromRule(command.TenantId, command.Subject, command.RuleId, command.Visits, command.Source, _clock.GetUtcNow()),
                cancellationToken).ConfigureAwait(false);
            await _grants.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        });
}
