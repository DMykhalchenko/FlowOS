// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

/// <summary>
/// D52-X39c (#11551) — which of these purchases are gifts this person paid for, in whatever space: «Мої оплати» names each as a gift. Crosses spaces as that list does, and answers only
/// for the buyer's own, so a purchase id of anybody else's gift adds nothing.
/// </summary>
public sealed record GetBuyerGiftsQuery(PlatformActorId Buyer, IReadOnlyCollection<MembershipPurchaseId> PurchaseIds);

/// <summary><see cref="CanBeActivated"/> is true for an issued gift nobody has activated whose date has not passed.</summary>
public sealed record BuyerGiftSummary(
    Guid PurchaseId, TenantId TenantId, Guid PlanId, string PlanName, int VisitCount, bool IsUnlimited, string RecipientName, bool CanBeActivated);

public sealed class GetBuyerGiftsQueryHandler
{
    private readonly IMembershipPurchaseRepository _purchases;
    private readonly IMembershipGiftRepository _gifts;
    private readonly TimeProvider _clock;

    public GetBuyerGiftsQueryHandler(IMembershipPurchaseRepository purchases, IMembershipGiftRepository gifts, TimeProvider clock)
    {
        _purchases = purchases;
        _gifts = gifts;
        _clock = clock;
    }

    public async Task<IReadOnlyList<BuyerGiftSummary>> HandleAsync(GetBuyerGiftsQuery query, CancellationToken cancellationToken)
    {
        if (query.PurchaseIds.Count == 0)
            return [];

        var purchases = await _purchases.GetGiftsOfBuyerAsync(query.Buyer, query.PurchaseIds, cancellationToken).ConfigureAwait(false);
        if (purchases.Count == 0)
            return [];

        var gifts = await _gifts.GetByPurchasesAsync(purchases.Select(p => p.Id.Value).ToList(), cancellationToken).ConfigureAwait(false);
        var issued = gifts.ToDictionary(g => g.PurchaseId);
        var now = _clock.GetUtcNow();

        return purchases
            .Where(p => p.GiftRecipientName is not null)
            .Select(p => new BuyerGiftSummary(
                p.Id.Value, p.TenantId, p.PlanId.Value, p.PlanName, p.VisitCount, p.IsUnlimited, p.GiftRecipientName!,
                issued.TryGetValue(p.Id.Value, out var gift) && gift.State == GiftState.Issued && !gift.IsPastDate(now)))
            .ToList();
    }
}
