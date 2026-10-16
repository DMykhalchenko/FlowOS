// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Web.Notifications.ActionItems;

// The client took the seat: a confirmed booking for the slot they were offered closes THEIR «take the seat» item. The
// event carries no waitlist entry, so it is matched on the client and the slot (D24 A0 note, 5.1). A booking for a
// platform actor with no studio client has no such item, and a booking nobody was offered the seat for closes nothing.
internal sealed class BookingConfirmedActionItemHandler : ActionItemOutboxHandler<BookingConfirmed>
{
    public override string EventType => typeof(BookingConfirmed).FullName!;

    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    public BookingConfirmedActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected override async Task HandleAsync(BookingConfirmed domainEvent, CancellationToken cancellationToken)
    {
        if (domainEvent.ClientIdOrNull is not { } client)
            return;

        await _resolve.HandleAsync(
            new ResolveActionItemsCommand(
                ActionItemType.TakeSeat,
                ActionItemSubjectKind.Slot,
                domainEvent.SlotId.Value,
                _time.GetUtcNow(),
                RecipientRef: RecipientRef.ForClient(client.Value).ToString()),
            cancellationToken).ConfigureAwait(false);
    }
}
