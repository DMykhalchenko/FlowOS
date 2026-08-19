// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

// #3639 — the studio's payment-expiry seat policy. An absent row means the studio never configured it,
// which reads as ReleaseOnExpiry — the owner-ruled default (2026-08-05): an unpaid-but-held seat is
// invisible to the studio, so releasing it is the safer default whether or not the studio ever visits
// the setting. Callers must still gate on PaymentTimingPolicy.Required (GetPaymentTimingPolicyQuery) —
// this value is meaningless under Off/Optional.
public sealed record GetPaymentExpirySeatPolicyQuery(TenantId TenantId);

public sealed class GetPaymentExpirySeatPolicyQueryHandler
{
    private readonly ITenantPaymentPolicyRepository _policies;

    public GetPaymentExpirySeatPolicyQueryHandler(ITenantPaymentPolicyRepository policies) => _policies = policies;

    public async Task<PaymentExpirySeatPolicy> HandleAsync(GetPaymentExpirySeatPolicyQuery query, CancellationToken cancellationToken)
    {
        var policy = await _policies.FindByTenantAsync(query.TenantId, cancellationToken).ConfigureAwait(false);
        return policy?.ExpirySeatPolicy ?? PaymentExpirySeatPolicy.ReleaseOnExpiry;
    }
}
