// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Web.Booking;

// #8668 — Booking's other half of ClassCancelled: CancelBookingsOnClassCancelledHandler takes the bookings, this
// closes the queue. A separate subscriber, not a second call in that one, so a failure in either is retried on
// its own and cannot hold back the refund and participant notice the booking half owns. Idempotent: a
// redelivery finds no live entry.
public sealed class CloseWaitlistOnClassCancelledHandler : IOutboxEventHandler
{
    private readonly CloseWaitlistForCancelledSlotHandler _close;

    public CloseWaitlistOnClassCancelledHandler(CloseWaitlistForCancelledSlotHandler close) => _close = close;

    public string EventType => typeof(FlowOS.Modules.Scheduling.Domain.Events.ClassCancelled).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<ClassCancelledPayload>(message.Payload);
        if (payload?.SlotId is null)
            throw new InvalidOperationException("outbox.class_cancelled_unreadable");

        await _close.HandleAsync(new CloseWaitlistForCancelledSlotCommand(new SlotId(payload.SlotId.Value)), cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record ClassCancelledPayload(GuidValue? SlotId);

    private sealed record GuidValue(Guid Value);
}
