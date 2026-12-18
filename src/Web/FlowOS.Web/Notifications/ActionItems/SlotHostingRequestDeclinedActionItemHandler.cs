// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Scheduling.Domain.Events;

namespace FlowOS.Web.Notifications.ActionItems;

// DEC-249 D21-K1 (#7422) — the studio declined the request: the item closes as Declined (#13209),
// since the studio answered with «no». Closing an item that is closed, or that was never opened, changes nothing.
internal sealed class SlotHostingRequestDeclinedActionItemHandler : ActionItemOutboxHandler<SlotHostingRequestDeclined>
{
    public override string EventType => typeof(SlotHostingRequestDeclined).FullName!;

    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    public SlotHostingRequestDeclinedActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected override async Task HandleAsync(SlotHostingRequestDeclined domainEvent, CancellationToken cancellationToken)
    {
        await _resolve.HandleAsync(
            new ResolveActionItemsCommand(
                ActionItemType.SlotHostingRequest,
                ActionItemSubjectKind.SlotHostingRequest,
                domainEvent.RequestId.Value,
                _time.GetUtcNow(),
                AsDeclined: true),
            cancellationToken).ConfigureAwait(false);
    }
}
