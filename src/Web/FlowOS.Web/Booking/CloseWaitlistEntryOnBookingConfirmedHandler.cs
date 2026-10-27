// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Web.Booking;

// #8667 — a client who books a slot directly leaves that slot's queue. A separate subscriber of BookingConfirmed,
// so a failure here is retried on its own and cannot hold back the order, notice and participant consumers.
// A booking with no tenant or no client (a venue-less, platform-actor-subject one) has no queue entry to close.
public sealed class CloseWaitlistEntryOnBookingConfirmedHandler : IOutboxEventHandler
{
    private readonly CloseQueuedEntryOnBookingHandler _close;

    public CloseWaitlistEntryOnBookingConfirmedHandler(CloseQueuedEntryOnBookingHandler close) => _close = close;

    public string EventType => typeof(FlowOS.Modules.Booking.Domain.Events.BookingConfirmed).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<BookingConfirmedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.booking_confirmed_unreadable");

        if (payload.TenantId is null || payload.ClientId is null || payload.SlotId is null)
            return;

        await _close.HandleAsync(
                new CloseQueuedEntryOnBookingCommand(
                    new TenantId(payload.TenantId.Value), new ClientId(payload.ClientId.Value), new SlotId(payload.SlotId.Value)),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record BookingConfirmedPayload(GuidValue? TenantId, GuidValue? ClientId, GuidValue? SlotId);

    private sealed record GuidValue(Guid Value);
}
