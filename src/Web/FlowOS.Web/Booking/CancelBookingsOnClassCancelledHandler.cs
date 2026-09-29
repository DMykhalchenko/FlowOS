// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Web.Booking;

// #6591 — Scheduling's ClassCancelled used to reach only calendar sync and rent, so a cancelled class left
// its bookings Confirmed and told nobody. This is Booking's half: it cancels each live booking, and the
// BookingCancelled that raises carries the refund and the participant notice the existing consumers own.
// Web is the composition root, so it is the one place that may hold both modules' vocabulary (the same
// separation WaitlistPromotionOnCancellationHandler keeps). Idempotent: a redelivery finds nothing live.
public sealed class CancelBookingsOnClassCancelledHandler : IOutboxEventHandler
{
    private readonly CancelBookingsForCancelledSlotHandler _cancel;

    public CancelBookingsOnClassCancelledHandler(CancelBookingsForCancelledSlotHandler cancel) => _cancel = cancel;

    public string EventType => typeof(FlowOS.Modules.Scheduling.Domain.Events.ClassCancelled).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<ClassCancelledPayload>(message.Payload);
        if (payload?.SlotId is null)
            throw new InvalidOperationException("outbox.class_cancelled_unreadable");

        await _cancel.HandleAsync(new CancelBookingsForCancelledSlotCommand(new SlotId(payload.SlotId.Value)), cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record ClassCancelledPayload(GuidValue? SlotId);

    private sealed record GuidValue(Guid Value);
}
