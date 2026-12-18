// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Web.Wallet;

// A cancelled booking's pass says so. A cancelled class reaches here too: each of its bookings raises this event.
public sealed class WalletPassOnBookingCancelledHandler(WalletPassChanges changes) : IOutboxEventHandler
{
    public string EventType => typeof(FlowOS.Modules.Booking.Domain.Events.BookingCancelled).FullName!;

    public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<Payload>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        return changes.MarkBookingAsync(payload.BookingId.Value, payload.OccurredAtUtc, cancellationToken);
    }

    private sealed record Payload(GuidValue BookingId, DateTimeOffset OccurredAtUtc);

    private sealed record GuidValue(Guid Value);
}
