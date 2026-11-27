// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

/// <summary>
/// D52-X39b (#11551) — the buyer's own view of one gift they paid for or are paying for: the purchase and, once the money landed, the gift with its code.
/// The code opens the gift for whoever holds it, so it is answered only to the person who bought it, and only for the plan the page is about; anyone and anything else gets
/// <c>null</c>, which reads the same as «no such purchase». Unlike <see cref="GetLatestMembershipPurchaseForPlanQuery"/> it answers for any of the buyer's gifts, not only the newest:
/// «Мої оплати» opens an older one.
/// </summary>
public sealed record GetBuyerGiftPurchaseQuery(TenantId TenantId, MembershipPurchaseId PurchaseId, MembershipPlanId PlanId, PlatformActorId Buyer);

/// <summary>An issued gift as its buyer reads it. <see cref="CanBeActivated"/> is false once the gift was activated, returned or its date passed.</summary>
public sealed record BuyerGiftDto(string Code, DateTimeOffset ValidUntil, bool CanBeActivated);

public sealed record BuyerGiftPurchase(MembershipPurchaseDto Purchase, BuyerGiftDto? Gift);

public sealed class GetBuyerGiftPurchaseQueryHandler
{
    private readonly IMembershipPurchaseRepository _purchases;
    private readonly IMembershipGiftRepository _gifts;
    private readonly TimeProvider _clock;

    public GetBuyerGiftPurchaseQueryHandler(IMembershipPurchaseRepository purchases, IMembershipGiftRepository gifts, TimeProvider clock)
    {
        _purchases = purchases;
        _gifts = gifts;
        _clock = clock;
    }

    public async Task<BuyerGiftPurchase?> HandleAsync(GetBuyerGiftPurchaseQuery query, CancellationToken cancellationToken)
    {
        var purchase = await _purchases.FindAsync(query.PurchaseId, query.TenantId, cancellationToken).ConfigureAwait(false);
        if (purchase is null || purchase.GiftBuyer != query.Buyer || purchase.PlanId != query.PlanId)
            return null;

        var gift = purchase.Status == MembershipPurchaseStatus.Completed
            ? await _gifts.FindByPurchaseAsync(query.TenantId, purchase.Id.Value, cancellationToken).ConfigureAwait(false)
            : null;

        return new BuyerGiftPurchase(
            MembershipPurchaseDto.From(purchase),
            gift is null ? null : new BuyerGiftDto(gift.Code.Value, gift.ValidUntil, gift.State == GiftState.Issued && !gift.IsPastDate(_clock.GetUtcNow())));
    }
}
