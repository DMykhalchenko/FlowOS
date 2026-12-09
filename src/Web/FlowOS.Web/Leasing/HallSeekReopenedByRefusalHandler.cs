// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Domain.Events;
using FlowOS.Web.Notifications.ActionItems;

namespace FlowOS.Web.Leasing;

// D52-X63x (4), #12476: the hall's owner refused a rental that had answered the teacher's «Шукаю зал» request, so the request is open again.
internal sealed class HallSeekReopenedByRefusalHandler(ReopenHallSeekRequestOnRefusalHandler reopen, TimeProvider time) : ActionItemOutboxHandler<HallRentalDeclined>
{
    public override string EventType => typeof(HallRentalDeclined).FullName!;

    protected override async Task HandleAsync(HallRentalDeclined domainEvent, CancellationToken cancellationToken) =>
        await reopen.HandleAsync(new ReopenHallSeekRequestOnRefusalCommand(domainEvent.RequesterActorId, domainEvent.HallId, time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
}
