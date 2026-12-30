// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Commands;

public sealed record GrantRuleDiscountCommand(
    TenantId TenantId, GamificationSubject Subject, RewardRuleId RuleId, int Percent, string Source);

// #8074 — a discount given because a studio's rule fired. Idempotent on (tenant, subject, source) like every award; the coupon is made from the
// event it raises.
public sealed class GrantRuleDiscountHandler
{
    private readonly IRewardGrantRepository _grants;
    private readonly TimeProvider _clock;

    public GrantRuleDiscountHandler(IRewardGrantRepository grants, TimeProvider? clock = null)
    {
        _grants = grants;
        _clock = clock ?? TimeProvider.System;
    }

    public Task HandleAsync(GrantRuleDiscountCommand command, CancellationToken cancellationToken)
        => GamificationConflict.RunAsync(async () =>
        {
            if (await _grants.ExistsBySourceAsync(command.TenantId, command.Subject, command.Source, cancellationToken).ConfigureAwait(false))
                return;

            await _grants.AddAsync(
                RewardGrant.GrantDiscountFromRule(command.TenantId, command.Subject, command.RuleId, command.Percent, command.Source, _clock.GetUtcNow()),
                cancellationToken).ConfigureAwait(false);
            await _grants.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        });
}
