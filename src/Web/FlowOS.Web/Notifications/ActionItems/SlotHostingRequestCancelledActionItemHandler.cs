// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Scheduling.Domain.Events;

namespace FlowOS.Web.Notifications.ActionItems;

// DEC-249 D21-K1 (#7422) — the request was cancelled while Pending (the teacher withdrew it, or the studio
// declined to wait): the item closes. Closing an item that is closed, or that was never opened, changes nothing.
internal sealed class SlotHostingRequestCancelledActionItemHandler : ActionItemOutboxHandler<SlotHostingRequestCancelled>
{
    public override string EventType => typeof(SlotHostingRequestCancelled).FullName!;

    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    public SlotHostingRequestCancelledActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected override async Task HandleAsync(SlotHostingRequestCancelled domainEvent, CancellationToken cancellationToken)
    {
        await _resolve.HandleAsync(
            new ResolveActionItemsCommand(
                ActionItemType.SlotHostingRequest,
                ActionItemSubjectKind.SlotHostingRequest,
                domainEvent.RequestId.Value,
                _time.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
    }
}
