// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Web.Platform;

namespace FlowOS.Web.Memberships;

// #12080 (review of #12131) — a gift purchase of a buyer who deleted their account was cancelled after the deletion (its payment expired or was abandoned): it will never deliver, so its words go.
// Only this layer can read accounts; a live buyer's cancelled purchase keeps them.
public sealed class DeletedBuyerWordsOnGiftPurchaseCancelled(
    IMembershipPurchaseRepository purchases, IActorAddressResolver accounts, EraseCancelledGiftPurchaseWordsHandler erase) : IOutboxEventHandler
{
    public string EventType => typeof(MembershipPurchaseCancelled).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var cancelled = JsonSerializer.Deserialize<MembershipPurchaseCancelled>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        var purchase = await purchases.FindAsync(cancelled.PurchaseId, cancelled.TenantId, cancellationToken).ConfigureAwait(false);
        if (purchase?.GiftBuyer is not { } buyer)
            return;

        if (await accounts.FindLiveAccountAsync(buyer, cancellationToken).ConfigureAwait(false) is not null)
            return;

        await erase.HandleAsync(new EraseCancelledGiftPurchaseWordsCommand(cancelled.TenantId, cancelled.PurchaseId), cancellationToken).ConfigureAwait(false);
    }
}
