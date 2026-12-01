// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

/// <summary>D52-X39 (#11551) — «Подарунки · не активовані» of a space: the gifts it sold that nobody has activated and that still can be. The seller never needs the code, so none is returned: the code opens the gift.</summary>
public sealed record GetUnactivatedGiftsQuery(TenantId TenantId);

/// <summary><see cref="BuyerClientId"/> is the buyer's client record in the space (the caller names it); the terms are the purchase's, what was paid for.</summary>
public sealed record UnactivatedGiftDto(Guid GiftId, Guid BuyerClientId, string RecipientName, string PlanName, int VisitCount, bool IsUnlimited, DateTimeOffset ValidUntil);

public sealed class GetUnactivatedGiftsQueryHandler
{
    private readonly IMembershipGiftRepository _gifts;
    private readonly IMembershipPurchaseRepository _purchases;
    private readonly TimeProvider _clock;

    public GetUnactivatedGiftsQueryHandler(IMembershipGiftRepository gifts, IMembershipPurchaseRepository purchases, TimeProvider clock)
    {
        _gifts = gifts;
        _purchases = purchases;
        _clock = clock;
    }

    /// <summary>The one that ends soonest first.</summary>
    public async Task<IReadOnlyList<UnactivatedGiftDto>> HandleAsync(GetUnactivatedGiftsQuery query, CancellationToken cancellationToken)
    {
        var gifts = await _gifts.GetUnactivatedAsync(query.TenantId, _clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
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
                return new UnactivatedGiftDto(g.Id.Value, purchase.ClientId.Value, g.RecipientName, g.PlanName, purchase.VisitCount, purchase.IsUnlimited, g.ValidUntil);
            })
            .ToList();
    }
}
