// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

// #3239 (Epic #3237) — the studio's trial-class policy. An absent row means the studio never configured it,
// which reads as DISABLED (no trial offered) — so existing studios offer no trial until they opt in.
public sealed record GetTrialClassPolicyQuery(TenantId TenantId);

public sealed record TrialClassPolicyResult(bool Enabled, TrialPricingMode Mode, long? DiscountedPriceKopecks)
{
    // The read for a studio with no policy row: disabled, so nothing is offered.
    public static TrialClassPolicyResult Disabled { get; } = new(false, TrialPricingMode.Free, null);
}

public sealed class GetTrialClassPolicyQueryHandler
{
    private readonly ITenantTrialPolicyRepository _policies;

    public GetTrialClassPolicyQueryHandler(ITenantTrialPolicyRepository policies) => _policies = policies;

    public async Task<TrialClassPolicyResult> HandleAsync(GetTrialClassPolicyQuery query, CancellationToken cancellationToken)
    {
        var policy = await _policies.FindByTenantAsync(query.TenantId, cancellationToken).ConfigureAwait(false);
        return policy is null
            ? TrialClassPolicyResult.Disabled
            : new TrialClassPolicyResult(policy.Enabled, policy.Mode, policy.DiscountedPriceKopecks);
    }
}
