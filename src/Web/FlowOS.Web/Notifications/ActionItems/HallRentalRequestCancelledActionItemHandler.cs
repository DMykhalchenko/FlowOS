// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Leasing.Domain.Events;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;

namespace FlowOS.Web.Notifications.ActionItems;

// D18-H1 (#7360) — The teacher withdrew it before an answer, or a confirmed one was cancelled later (then there is no open item and this changes nothing): the item closes. Closing an item that is closed, or that was never opened, changes nothing.
internal sealed class HallRentalRequestCancelledActionItemHandler : ActionItemOutboxHandler<HallRentalCancelled>
{
    public override string EventType => typeof(HallRentalCancelled).FullName!;

    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    public HallRentalRequestCancelledActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected override async Task HandleAsync(HallRentalCancelled domainEvent, CancellationToken cancellationToken)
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
