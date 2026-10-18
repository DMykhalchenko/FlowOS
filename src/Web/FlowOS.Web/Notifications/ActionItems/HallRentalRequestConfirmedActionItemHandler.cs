// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Leasing.Domain.Events;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;

namespace FlowOS.Web.Notifications.ActionItems;

// D18-H1 (#7360) — The host confirmed it (or it was confirmed under Auto confirmation): the item is DONE. Closing an item that is closed, or that was never opened, changes nothing.
internal sealed class HallRentalRequestConfirmedActionItemHandler : ActionItemOutboxHandler<HallRentalConfirmed>
{
    public override string EventType => typeof(HallRentalConfirmed).FullName!;

    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    public HallRentalRequestConfirmedActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected override async Task HandleAsync(HallRentalConfirmed domainEvent, CancellationToken cancellationToken)
    {
        await _resolve.HandleAsync(
            new ResolveActionItemsCommand(
                ActionItemType.HallRentalRequest,
                ActionItemSubjectKind.HallRentalRequest,
                domainEvent.RequestId.Value,
                _time.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
    }
}
