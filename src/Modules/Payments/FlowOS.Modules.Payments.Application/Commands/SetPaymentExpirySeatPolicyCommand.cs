using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// #3639 — set (upsert) the studio's payment-expiry seat policy. Idempotent, same shape as
// SetPaymentTimingPolicyCommand: a studio with no row yet gets one created; an existing one is updated
// in place.
public sealed record SetPaymentExpirySeatPolicyCommand(TenantId TenantId, PaymentExpirySeatPolicy Policy);

public sealed class SetPaymentExpirySeatPolicyHandler
{
    private readonly ITenantPaymentPolicyRepository _policies;

    public SetPaymentExpirySeatPolicyHandler(ITenantPaymentPolicyRepository policies) => _policies = policies;

    public async Task HandleAsync(SetPaymentExpirySeatPolicyCommand command, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var existing = await _policies.FindByTenantAsync(command.TenantId, cancellationToken).ConfigureAwait(false);
        if (existing is null)
            await _policies.AddAsync(
                TenantPaymentPolicy.Create(command.TenantId, PaymentTimingPolicy.Off, now, command.Policy),
                cancellationToken).ConfigureAwait(false);
        else
            existing.SetExpirySeatPolicy(command.Policy, now);

        await _policies.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
