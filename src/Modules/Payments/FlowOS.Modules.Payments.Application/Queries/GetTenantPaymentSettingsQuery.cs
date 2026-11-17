// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

// DEC-260 D23-K7 / K8 — the studio's cash switch and the way its refunds go. An absent row reads as the defaults
// (cash accepted, the same way), so a studio that never touched the settings behaves exactly as before.
public sealed record GetTenantPaymentSettingsQuery(TenantId TenantId);

public sealed record TenantPaymentSettings(bool CashAccepted, RefundDestination RefundDestination)
{
    public static TenantPaymentSettings Default { get; } = new(true, RefundDestination.SameWay);
}

public sealed class GetTenantPaymentSettingsQueryHandler
{
    private readonly ITenantPaymentPolicyRepository _policies;

    public GetTenantPaymentSettingsQueryHandler(ITenantPaymentPolicyRepository policies) => _policies = policies;

    public async Task<TenantPaymentSettings> HandleAsync(GetTenantPaymentSettingsQuery query, CancellationToken cancellationToken)
    {
        var policy = await _policies.FindByTenantAsync(query.TenantId, cancellationToken).ConfigureAwait(false);
        return policy is null
            ? TenantPaymentSettings.Default
            : new TenantPaymentSettings(policy.CashAccepted, policy.RefundDestination);
    }
}
