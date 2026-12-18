// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Leasing.Domain.Events;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;

namespace FlowOS.Web.Notifications.ActionItems;

// D18-H1 (#7360) — The host declined it: the item closes as Declined (#13205), since the host answered with «no». Closing an item that is closed, or that was never opened, changes nothing.
internal sealed class HallRentalRequestDeclinedActionItemHandler : ActionItemOutboxHandler<HallRentalDeclined>
{
    public override string EventType => typeof(HallRentalDeclined).FullName!;

    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    public HallRentalRequestDeclinedActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected override async Task HandleAsync(HallRentalDeclined domainEvent, CancellationToken cancellationToken)
    {
        await _resolve.HandleAsync(
            new ResolveActionItemsCommand(
                ActionItemType.HallRentalRequest,
                ActionItemSubjectKind.HallRentalRequest,
                domainEvent.RequestId.Value,
                _time.GetUtcNow(),
                AsDeclined: true),
            cancellationToken).ConfigureAwait(false);
    }
}
