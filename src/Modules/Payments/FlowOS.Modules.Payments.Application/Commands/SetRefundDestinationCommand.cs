// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// DEC-260 D23-K8 — «Куди повертаємо». Upsert, idempotent. The choice is stored as given; whether it can be honoured
// is decided when a refund is made (RefundWay.Resolve), so it is accepted while cash is off.
public sealed record SetRefundDestinationCommand(TenantId TenantId, RefundDestination Destination);

public sealed class SetRefundDestinationHandler
{
    private readonly ITenantPaymentPolicyRepository _policies;
    private readonly TimeProvider _clock;

    public SetRefundDestinationHandler(ITenantPaymentPolicyRepository policies, TimeProvider clock)
    {
        _policies = policies;
        _clock = clock;
    }

    public async Task HandleAsync(SetRefundDestinationCommand command, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var policy = await _policies.FindByTenantAsync(command.TenantId, cancellationToken).ConfigureAwait(false);
        if (policy is null)
        {
            policy = TenantPaymentPolicy.Create(command.TenantId, PaymentTimingPolicy.Off, now);
            policy.SetRefundDestination(command.Destination, now);
            await _policies.AddAsync(policy, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            policy.SetRefundDestination(command.Destination, now);
        }

        await _policies.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
