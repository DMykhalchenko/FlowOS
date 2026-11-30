// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

// #11745 — what a teacher has set of her own payment rules. Each value is NULL when she has not set it (no row reads as both null): the caller falls back to the studio's, `teacher's ?? studio's`.
public sealed record GetPractitionerPaymentPolicyQuery(PlatformActorId ActorId);

public sealed record PractitionerPaymentPolicyView(PaymentTimingPolicy? TimingPolicy, bool? CashAccepted)
{
    public static PractitionerPaymentPolicyView NothingSet { get; } = new(null, null);
}

public sealed class GetPractitionerPaymentPolicyQueryHandler
{
    private readonly IPractitionerPaymentPolicyRepository _policies;

    public GetPractitionerPaymentPolicyQueryHandler(IPractitionerPaymentPolicyRepository policies) => _policies = policies;

    public async Task<PractitionerPaymentPolicyView> HandleAsync(GetPractitionerPaymentPolicyQuery query, CancellationToken cancellationToken)
    {
        var policy = await _policies.FindByActorAsync(query.ActorId, cancellationToken).ConfigureAwait(false);
        return policy is null ? PractitionerPaymentPolicyView.NothingSet : new PractitionerPaymentPolicyView(policy.TimingPolicy, policy.CashAccepted);
    }
}
