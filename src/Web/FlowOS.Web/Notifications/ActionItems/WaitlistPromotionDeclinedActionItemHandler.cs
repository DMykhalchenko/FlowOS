// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Web.Notifications.ActionItems;

// The client answered «no» (#7322). The item is DONE, not expired: the person did what the item asked, which was to answer; it is
// the offer that goes on to the next client. Only THIS client's item closes — the slot may have been offered to others.
internal sealed class WaitlistPromotionDeclinedActionItemHandler : ActionItemOutboxHandler<WaitlistPromotionDeclined>
{
    public override string EventType => typeof(WaitlistPromotionDeclined).FullName!;

    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    public WaitlistPromotionDeclinedActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected override async Task HandleAsync(WaitlistPromotionDeclined domainEvent, CancellationToken cancellationToken)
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
