// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// #3239 (Epic #3237) — set (upsert) the studio's trial-class policy. Idempotent, mirrors
// SetPaymentTimingPolicy: a studio with no row yet gets one created; an existing one is updated in place.
// The aggregate re-validates the mode/price invariants on both paths.
public sealed record SetTrialClassPolicyCommand(TenantId TenantId, bool Enabled, TrialPricingMode Mode, long? DiscountedPriceKopecks);

public sealed class SetTrialClassPolicyHandler
{
    private readonly ITenantTrialPolicyRepository _policies;

    public SetTrialClassPolicyHandler(ITenantTrialPolicyRepository policies) => _policies = policies;

    public async Task HandleAsync(SetTrialClassPolicyCommand command, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var existing = await _policies.FindByTenantAsync(command.TenantId, cancellationToken).ConfigureAwait(false);
        if (existing is null)
            await _policies.AddAsync(
                TenantTrialPolicy.Create(command.TenantId, command.Enabled, command.Mode, command.DiscountedPriceKopecks, now),
                cancellationToken).ConfigureAwait(false);
        else
            existing.Set(command.Enabled, command.Mode, command.DiscountedPriceKopecks, now);

        await _policies.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
