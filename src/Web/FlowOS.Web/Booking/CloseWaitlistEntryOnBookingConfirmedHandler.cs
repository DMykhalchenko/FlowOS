// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Web.Booking;

// #8667 — a client who books a slot directly leaves that slot's queue. A separate subscriber of BookingConfirmed,
// so a failure here is retried on its own and cannot hold back the order, notice and participant consumers.
// A booking with no tenant (a venue-less one) has no queue entry to close.
public sealed class CloseWaitlistEntryOnBookingConfirmedHandler : IOutboxEventHandler
{
    private readonly CloseQueuedEntryOnBookingHandler _close;

    public CloseWaitlistEntryOnBookingConfirmedHandler(CloseQueuedEntryOnBookingHandler close) => _close = close;

    public string EventType => typeof(FlowOS.Modules.Booking.Domain.Events.BookingConfirmed).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<BookingConfirmedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.booking_confirmed_unreadable");

        if (payload.TenantId is null || payload.SlotId is null)
            return;

        // DEC-282 (#8781) — a practitioner's student booked under the hall's tenant (no client): their entry is an actor subject's.
        BookingSubject subject;
        if (payload.Subject is { Kind: BookingSubjectKind.PlatformActor } actor)
            subject = new BookingSubject(actor.Kind, actor.Id);
        else if (payload.ClientId is not null)
            subject = BookingSubject.OfClient(new ClientId(payload.ClientId.Value));
        else
            return;

        await _close.HandleAsync(
                new CloseQueuedEntryOnBookingCommand(new TenantId(payload.TenantId.Value), subject, new SlotId(payload.SlotId.Value)),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record BookingConfirmedPayload(GuidValue? TenantId, GuidValue? ClientId, GuidValue? SlotId, BookingSubjectPayload? Subject = null);

    private sealed record BookingSubjectPayload(BookingSubjectKind Kind, Guid Id);

    private sealed record GuidValue(Guid Value);
}
