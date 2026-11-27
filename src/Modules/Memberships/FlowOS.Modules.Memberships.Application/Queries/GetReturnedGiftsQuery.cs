// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

/// <summary>D52-X39d (#11551) — «Подарунки · повернені» of a space: the gifts it sold whose money went back to the buyer in the last <see cref="GetReturnedGiftsQueryHandler.ShownForDays"/> days. As with the open ones, no code is returned.</summary>
public sealed record GetReturnedGiftsQuery(TenantId TenantId);

/// <summary><see cref="BuyerClientId"/> is the buyer's client record in the space (the caller names it); the terms are the purchase's. <see cref="PaidAt"/> is when the gift was issued, which is when its payment settled.</summary>
public sealed record ReturnedGiftDto(Guid GiftId, Guid BuyerClientId, string RecipientName, string PlanName, int VisitCount, bool IsUnlimited, DateTimeOffset PaidAt, DateTimeOffset ReturnedAt);

public sealed class GetReturnedGiftsQueryHandler
{
    /// <summary>Owner 2026-11-27 (#11551): a returned gift stays in the space's list for 90 days after the money went back.</summary>
    public const int ShownForDays = 90;

    private readonly IMembershipGiftRepository _gifts;
    private readonly IMembershipPurchaseRepository _purchases;
    private readonly TimeProvider _clock;

    public GetReturnedGiftsQueryHandler(IMembershipGiftRepository gifts, IMembershipPurchaseRepository purchases, TimeProvider clock)
    {
        _gifts = gifts;
        _purchases = purchases;
        _clock = clock;
    }

    /// <summary>The one returned last first.</summary>
    public async Task<IReadOnlyList<ReturnedGiftDto>> HandleAsync(GetReturnedGiftsQuery query, CancellationToken cancellationToken)
    {
        var gifts = await _gifts.GetReturnedSinceAsync(query.TenantId, _clock.GetUtcNow().AddDays(-ShownForDays), cancellationToken).ConfigureAwait(false);
        if (gifts.Count == 0)
            return [];

        var purchases = await _purchases
            .GetByIdsAsync(query.TenantId, gifts.Select(g => new MembershipPurchaseId(g.PurchaseId)).ToList(), cancellationToken)
            .ConfigureAwait(false);
        var byId = purchases.ToDictionary(p => p.Id.Value);

        return gifts
            .Where(g => byId.ContainsKey(g.PurchaseId))
            .Select(g =>
            {
                var purchase = byId[g.PurchaseId];
                // A gift is stored Refunded only through MembershipGift.Refund, which stamps the day.
                return new ReturnedGiftDto(g.Id.Value, purchase.ClientId.Value, g.RecipientName, g.PlanName, purchase.VisitCount, purchase.IsUnlimited, g.IssuedAt, g.RefundedAt!.Value);
            })
            .ToList();
    }
}
