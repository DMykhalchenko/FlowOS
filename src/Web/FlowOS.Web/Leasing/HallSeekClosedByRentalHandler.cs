// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Domain.Events;
using FlowOS.Web.Notifications.ActionItems;

namespace FlowOS.Web.Leasing;

// D52-X63x (4), #12375: a rental asked for by a teacher whose open «Шукаю зал» request was told about that hall ends the request (the row «зал підійшов» then closes on HallSeekRequestBooked).
internal sealed class HallSeekClosedByRentalHandler(CloseHallSeekRequestOnRentalHandler close, TimeProvider time) : ActionItemOutboxHandler<HallRentalRequested>
{
    public override string EventType => typeof(HallRentalRequested).FullName!;

    protected override async Task HandleAsync(HallRentalRequested domainEvent, CancellationToken cancellationToken) =>
        await close.HandleAsync(new CloseHallSeekRequestOnRentalCommand(domainEvent.RequesterActorId, domainEvent.HallId, time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
}
