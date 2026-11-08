// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

// #8314 (D52-M4): what a membership was sold for, so the extension sheet starts from the same amount. Null when nothing priced it.
public sealed record GetMembershipSalePriceQuery(TenantId TenantId, MembershipId MembershipId);

public sealed class GetMembershipSalePriceQueryHandler
{
    private readonly IMembershipPurchaseRepository _purchases;

    public GetMembershipSalePriceQueryHandler(IMembershipPurchaseRepository purchases) => _purchases = purchases;

    public Task<long?> HandleAsync(GetMembershipSalePriceQuery query, CancellationToken cancellationToken)
        => _purchases.FindSalePriceKopecksAsync(query.TenantId, query.MembershipId, cancellationToken);
}
