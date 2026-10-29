// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Web.Notifications.ActionItems;

// The offer ran out and nobody took the seat. The item closes as EXPIRED, not as done, so the inbox row does not say
// the person did something they did not — and only THIS client's item, since the slot may have been offered to others.
internal sealed class WaitlistPromotionExpiredActionItemHandler : ActionItemOutboxHandler<WaitlistPromotionExpired>
{
    public override string EventType => typeof(WaitlistPromotionExpired).FullName!;

    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    public WaitlistPromotionExpiredActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected override async Task HandleAsync(WaitlistPromotionExpired domainEvent, CancellationToken cancellationToken)
    {
        await _resolve.HandleAsync(
            new ResolveActionItemsCommand(
                ActionItemType.TakeSeat,
                ActionItemSubjectKind.Slot,
                domainEvent.SlotId.Value,
                _time.GetUtcNow(),
                RecipientRef: WaitlistRecipient.Of(domainEvent.SubjectKind, domainEvent.ClientId.Value).ToString(),
                AsExpired: true),
            cancellationToken).ConfigureAwait(false);
    }
}
