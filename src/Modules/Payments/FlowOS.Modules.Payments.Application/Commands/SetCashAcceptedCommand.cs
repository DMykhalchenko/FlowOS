// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// DEC-260 D23-K7 — «приймаємо готівку». Upsert, idempotent: a studio with no policy row yet gets one (the other
// settings at their defaults), an existing row changes in place.
public sealed record SetCashAcceptedCommand(TenantId TenantId, bool Accepted);

public sealed class SetCashAcceptedHandler
{
    private readonly ITenantPaymentPolicyRepository _policies;
    private readonly TimeProvider _clock;

    public SetCashAcceptedHandler(ITenantPaymentPolicyRepository policies, TimeProvider clock)
    {
        _policies = policies;
        _clock = clock;
    }

    public async Task HandleAsync(SetCashAcceptedCommand command, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var policy = await _policies.FindByTenantAsync(command.TenantId, cancellationToken).ConfigureAwait(false);
        if (policy is null)
        {
            policy = TenantPaymentPolicy.Create(command.TenantId, PaymentTimingPolicy.Off, now);
            policy.SetCashAccepted(command.Accepted, now);
            await _policies.AddAsync(policy, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            policy.SetCashAccepted(command.Accepted, now);
        }

        await _policies.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
