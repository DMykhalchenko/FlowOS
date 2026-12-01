// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// #11745 — a teacher saves her own payment rules. Upsert, idempotent: a person with no row yet gets one; each value is nullable, and null puts that rule back to «not set» (the studio's governs).
public sealed record SetPractitionerPaymentPolicyCommand(PlatformActorId ActorId, PaymentTimingPolicy? TimingPolicy, bool? CashAccepted);

public sealed class SetPractitionerPaymentPolicyHandler
{
    private readonly IPractitionerPaymentPolicyRepository _policies;
    private readonly TimeProvider _clock;

    public SetPractitionerPaymentPolicyHandler(IPractitionerPaymentPolicyRepository policies, TimeProvider clock)
    {
        _policies = policies;
        _clock = clock;
    }

    public async Task HandleAsync(SetPractitionerPaymentPolicyCommand command, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var policy = await _policies.FindByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        if (policy is null)
        {
            policy = PractitionerPaymentPolicy.Create(command.ActorId, now);
            policy.Set(command.TimingPolicy, command.CashAccepted, now);
            await _policies.AddAsync(policy, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            policy.Set(command.TimingPolicy, command.CashAccepted, now);
        }

        await _policies.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
