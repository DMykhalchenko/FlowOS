// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Web.Notifications.ActionItems;

// The client answered «yes» to the offered seat (#7322): their «take the seat» item is done. The booking itself is a separate
// fact, and BookingConfirmed closes the same item if it arrives first — whichever comes first wins, the other is a no-op.
internal sealed class WaitlistPromotionAcceptedActionItemHandler : ActionItemOutboxHandler<WaitlistPromotionAccepted>
{
    public override string EventType => typeof(WaitlistPromotionAccepted).FullName!;

    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    public WaitlistPromotionAcceptedActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected override async Task HandleAsync(WaitlistPromotionAccepted domainEvent, CancellationToken cancellationToken)
    {
        await _resolve.HandleAsync(
            new ResolveActionItemsCommand(
                ActionItemType.TakeSeat,
                ActionItemSubjectKind.Slot,
                domainEvent.SlotId.Value,
                _time.GetUtcNow(),
                RecipientRef: WaitlistRecipient.Of(domainEvent.SubjectKind, domainEvent.ClientId.Value).ToString()),
            cancellationToken).ConfigureAwait(false);
    }
}
