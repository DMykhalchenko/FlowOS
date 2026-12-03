// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

public sealed record EraseSettledGiftWordsCommand(TenantId TenantId, MembershipGiftId GiftId);

// #12080 (owner, 04.12) — a gift whose buyer deleted their account kept its words while it was Issued, so that it still reached its recipient. Once it is settled (activated, expired or refunded) they go:
// the recipient's name and the wish, on the gift and on its purchase. The caller decides that the buyer's account is deleted; this module cannot read accounts. Quiet for a gift that is not found or not settled.
public sealed class EraseSettledGiftWordsHandler
{
    private readonly IMembershipGiftRepository _gifts;
    private readonly IMembershipPurchaseRepository _purchases;

    public EraseSettledGiftWordsHandler(IMembershipGiftRepository gifts, IMembershipPurchaseRepository purchases)
    {
        _gifts = gifts;
        _purchases = purchases;
    }

    /// <summary>True when the words were erased.</summary>
    public async Task<bool> HandleAsync(EraseSettledGiftWordsCommand command, CancellationToken cancellationToken)
    {
        var gift = await _gifts.FindAsync(command.TenantId, command.GiftId, cancellationToken).ConfigureAwait(false);
        if (gift is null || !gift.EraseWordsOnceSettled())
            return false;

        var purchase = await _purchases.FindAsync(new MembershipPurchaseId(gift.PurchaseId), command.TenantId, cancellationToken).ConfigureAwait(false);
        purchase?.EraseGiftWords();

        await _purchases.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }
}
