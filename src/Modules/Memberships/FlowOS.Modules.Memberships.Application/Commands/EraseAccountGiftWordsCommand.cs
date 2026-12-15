// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

public sealed record EraseAccountGiftWordsCommand(PlatformActorId Actor);

// #12080 (owner, 04.12) — a deleted account's gift words: the recipient's name and the wish on every gift the person bought or activated, and on the purchase that paid for it, are erased once the gift is
// settled (activated, expired or refunded). A gift still Issued keeps them, so a paid gift still reaches its recipient; its later settlement erases them (EraseSettledGiftWordsHandler). A gift purchase that was
// cancelled before any gift was issued delivers nothing either, and loses its words now. Amounts, dates and receipts stay. Idempotent: a redelivery erases what is already empty.
public sealed class EraseAccountGiftWordsHandler
{
    private readonly IMembershipGiftRepository _gifts;
    private readonly IMembershipPurchaseRepository _purchases;

    private readonly ITeacherMembershipRepository _teacher;

    public EraseAccountGiftWordsHandler(IMembershipGiftRepository gifts, IMembershipPurchaseRepository purchases, ITeacherMembershipRepository teacher)
    {
        _gifts = gifts;
        _purchases = purchases;
        _teacher = teacher;
    }

    /// <summary>How many gifts lost their words.</summary>
    public async Task<int> HandleAsync(EraseAccountGiftWordsCommand command, CancellationToken cancellationToken)
    {
        var settled = new List<MembershipGift>();
        foreach (var gift in await _gifts.GetInvolvingActorAsync(command.Actor, cancellationToken).ConfigureAwait(false))
        {
            if (gift.EraseWordsOnceSettled())
                settled.Add(gift);
        }

        var settledPurchases = settled.Select(g => g.PurchaseId).ToHashSet();

        // The person's own gift purchases: read by buyer, so a cancelled one with no gift is found too.
        foreach (var purchase in await _purchases.GetByGiftBuyerAsync(command.Actor, cancellationToken).ConfigureAwait(false))
        {
            if (settledPurchases.Remove(purchase.Id.Value) || purchase.Status == MembershipPurchaseStatus.Cancelled)
                purchase.EraseGiftWords();
        }

        // What is left are gifts the person ACTIVATED that someone else bought: their purchases are the other buyer's, read in each space by id.
        foreach (var space in settled.Where(g => settledPurchases.Contains(g.PurchaseId)).GroupBy(g => g.TenantId))
        {
            var ids = space.Select(g => new MembershipPurchaseId(g.PurchaseId)).ToList();
            foreach (var purchase in await _purchases.GetByIdsAsync(space.Key, ids, cancellationToken).ConfigureAwait(false))
                purchase.EraseGiftWords();
        }

        // One DbContext carries the gifts and the purchases, so one save writes them together.
        await _purchases.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return settled.Count + await EraseTeacherGiftsAsync(command.Actor, cancellationToken).ConfigureAwait(false);
    }

    // #12603 — the same rule for gifts of a teacher's plan. Gifts the deleted person SOLD keep the words: they are another buyer's.
    private async Task<int> EraseTeacherGiftsAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        var settled = new List<TeacherMembershipGift>();
        foreach (var gift in await _teacher.GetGiftsInvolvingAsync(actor, cancellationToken).ConfigureAwait(false))
        {
            if ((gift.Buyer == actor || gift.ActivatedBy == actor) && gift.EraseWordsOnceSettled())
                settled.Add(gift);
        }

        // The orders that paid for those gifts, whoever bought them.
        var ids = settled.Select(g => new TeacherGiftOrderId(g.PurchaseId)).ToList();
        foreach (var order in await _teacher.GetGiftOrdersByIdsAsync(ids, cancellationToken).ConfigureAwait(false))
            order.EraseWordsOnceClosed();

        // The person's own orders that ended with no gift.
        foreach (var order in await _teacher.GetGiftOrdersInvolvingAsync(actor, cancellationToken).ConfigureAwait(false))
        {
            if (order.Buyer == actor && order.Status is TeacherGiftOrderStatus.Cancelled or TeacherGiftOrderStatus.Lapsed)
                order.EraseWordsOnceClosed();
        }

        await _teacher.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return settled.Count;
    }
}
