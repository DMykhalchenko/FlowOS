// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

/// <summary>
/// The purchase page's resume/Returned read — mirrors <c>EventDetailClient.GetBookingPaymentStateAsync</c>'s
/// role for booking checkout: the caller already knows the purchase id (from the page's own URL/local state
/// after a redirect back from payment) and just needs to know where the attempt stands now.
/// </summary>
public sealed record GetMembershipPurchaseStateQuery(TenantId TenantId, MembershipPurchaseId PurchaseId);

public sealed record MembershipPurchaseState(MembershipPurchaseDto Purchase)
{
    public bool IsResolved => Purchase.Status != nameof(Domain.Aggregates.MembershipPurchaseStatus.Requested);
}

public sealed class GetMembershipPurchaseStateQueryHandler
{
    private readonly IMembershipPurchaseRepository _repository;
    public GetMembershipPurchaseStateQueryHandler(IMembershipPurchaseRepository repository) => _repository = repository;

    public async Task<MembershipPurchaseState?> HandleAsync(GetMembershipPurchaseStateQuery query, CancellationToken cancellationToken)
    {
        var purchase = await _repository.FindAsync(query.PurchaseId, query.TenantId, cancellationToken).ConfigureAwait(false);
        return purchase is null ? null : new MembershipPurchaseState(MembershipPurchaseDto.From(purchase));
    }
}
