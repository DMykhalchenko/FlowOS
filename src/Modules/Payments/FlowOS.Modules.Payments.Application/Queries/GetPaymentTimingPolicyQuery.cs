// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

// #2949 — the studio's booking payment-timing policy. An absent row means the studio never configured
// it, which reads as Off (current pay-at-studio behaviour) — so existing studios are unaffected.
public sealed record GetPaymentTimingPolicyQuery(TenantId TenantId);

public sealed class GetPaymentTimingPolicyQueryHandler
{
    private readonly ITenantPaymentPolicyRepository _policies;

    public GetPaymentTimingPolicyQueryHandler(ITenantPaymentPolicyRepository policies) => _policies = policies;

    public async Task<PaymentTimingPolicy> HandleAsync(GetPaymentTimingPolicyQuery query, CancellationToken cancellationToken)
    {
        var policy = await _policies.FindByTenantAsync(query.TenantId, cancellationToken).ConfigureAwait(false);
        return policy?.TimingPolicy ?? PaymentTimingPolicy.Off;
    }
}
