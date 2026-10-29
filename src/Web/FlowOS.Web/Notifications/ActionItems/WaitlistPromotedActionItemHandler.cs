// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Web.Notifications.ActionItems;

// A seat was freed and offered to a client on the waitlist: they have until PromotionExpiresAtUtc to take it. The event
// knows the CRM client, not the person, so the item is addressed to the client ref (the reader's refs include one per
// linked client). The subject is the slot, and the recipient is part of the key, so several clients offered the same slot
// each hold their own item.
internal sealed class WaitlistPromotedActionItemHandler : ActionItemOutboxHandler<WaitlistPromoted>
{
    public override string EventType => typeof(WaitlistPromoted).FullName!;

    private readonly CreateActionItemHandler _create;
    private readonly TimeProvider _time;

    public WaitlistPromotedActionItemHandler(CreateActionItemHandler create, TimeProvider time)
    {
        _create = create;
        _time = time;
    }

    protected override async Task HandleAsync(WaitlistPromoted domainEvent, CancellationToken cancellationToken)
    {
        await _create.HandleAsync(
            new CreateActionItemCommand(
                domainEvent.TenantId,
                ActionItemRecipient.From(WaitlistRecipient.Of(domainEvent.SubjectKind, domainEvent.ClientId.Value)),
                ActionItemType.TakeSeat,
                ActionItemSubjectKind.Slot,
                domainEvent.SlotId.Value,
                VisibleFromUtc: domainEvent.OccurredAtUtc,
                DeadlineUtc: domainEvent.PromotionExpiresAtUtc,
                ClassStartsAtUtc: null,
                Now: _time.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
    }
}
