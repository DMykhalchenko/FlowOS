// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Platform;

namespace FlowOS.Web.Memberships;

// #12080 (owner, 04.12) — a gift whose buyer deleted their account kept the recipient's name and the wish while it was Issued, so that it still reached its recipient. When it settles (activated, expired or
// refunded) they go. Only this layer can read accounts, so the buyer's account is asked here; a live buyer's gift keeps its words. One consumer per settling event, the same work.
public abstract class DeletedBuyerGiftWordsConsumer : IOutboxEventHandler
{
    private readonly IMembershipGiftRepository _gifts;
    private readonly IActorAddressResolver _accounts;
    private readonly EraseSettledGiftWordsHandler _erase;

    protected DeletedBuyerGiftWordsConsumer(IMembershipGiftRepository gifts, IActorAddressResolver accounts, EraseSettledGiftWordsHandler erase)
    {
        _gifts = gifts;
        _accounts = accounts;
        _erase = erase;
    }

    public abstract string EventType { get; }

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<GiftEventPayload>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        var gift = await _gifts.FindAsync(payload.TenantId, payload.GiftId, cancellationToken).ConfigureAwait(false);
        if (gift is null)
            return;

        if (await _accounts.FindLiveAccountAsync(gift.Buyer, cancellationToken).ConfigureAwait(false) is not null)
            return;

        await _erase.HandleAsync(new EraseSettledGiftWordsCommand(payload.TenantId, payload.GiftId), cancellationToken).ConfigureAwait(false);
    }

    private sealed record GiftEventPayload(TenantId TenantId, MembershipGiftId GiftId);
}
