// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// #2949 — set (upsert) the studio's booking payment-timing policy. Idempotent: a studio with no row
// yet gets one created; an existing one is updated in place.
public sealed record SetPaymentTimingPolicyCommand(TenantId TenantId, PaymentTimingPolicy Policy);

public sealed class SetPaymentTimingPolicyHandler
{
    private readonly ITenantPaymentPolicyRepository _policies;

    public SetPaymentTimingPolicyHandler(ITenantPaymentPolicyRepository policies) => _policies = policies;

    public async Task HandleAsync(SetPaymentTimingPolicyCommand command, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var existing = await _policies.FindByTenantAsync(command.TenantId, cancellationToken).ConfigureAwait(false);
        if (existing is null)
            await _policies.AddAsync(TenantPaymentPolicy.Create(command.TenantId, command.Policy, now), cancellationToken).ConfigureAwait(false);
        else
            existing.SetTimingPolicy(command.Policy, now);

        await _policies.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
