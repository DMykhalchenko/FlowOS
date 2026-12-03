// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

public sealed record EraseCancelledGiftPurchaseWordsCommand(TenantId TenantId, MembershipPurchaseId PurchaseId);

// #12080 (review of #12131) — a gift purchase that was still waiting for its money when its buyer deleted the account kept its words, since it might yet be paid and deliver. Cancelled later (the payment expired
// or was abandoned) it delivers nothing, and its words go. The caller decides that the buyer's account is deleted. Quiet for a purchase that is not found, not a gift, or not cancelled.
public sealed class EraseCancelledGiftPurchaseWordsHandler
{
    private readonly IMembershipPurchaseRepository _purchases;

    public EraseCancelledGiftPurchaseWordsHandler(IMembershipPurchaseRepository purchases) => _purchases = purchases;

    /// <summary>True when the words were erased.</summary>
    public async Task<bool> HandleAsync(EraseCancelledGiftPurchaseWordsCommand command, CancellationToken cancellationToken)
    {
        var purchase = await _purchases.FindAsync(command.PurchaseId, command.TenantId, cancellationToken).ConfigureAwait(false);
        if (purchase is not { IsGift: true, Status: MembershipPurchaseStatus.Cancelled })
            return false;

        purchase.EraseGiftWords();
        await _purchases.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }
}
