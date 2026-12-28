// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Memberships;

// DEC-420 (#10849) — the participant cancelled after the studio's window (DEC-274: the payment is kept, the cancellation event
// says WithoutRefund). A booking that was paid from a membership then takes one visit from it. Web is the composition root, so it
// may hold Booking's and Memberships' vocabulary. Idempotent on the booking (the command), safe under at-least-once delivery.
public sealed class LateCancelVisitOnBookingCancellationHandler : IOutboxEventHandler
{
    private readonly IBookingRepository _bookings;
    private readonly ConsumeLateCancelVisitHandler _consume;
    private readonly StudioTime _studioTime;

    public LateCancelVisitOnBookingCancellationHandler(
        IBookingRepository bookings, ConsumeLateCancelVisitHandler consume, StudioTime studioTime)
    {
        _bookings = bookings;
        _consume = consume;
        _studioTime = studioTime;
    }

    public string EventType => typeof(FlowOS.Modules.Booking.Domain.Events.BookingCancelled).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<BookingCancelledPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.booking_cancelled_unreadable");

        if (!payload.WithoutRefund)
            return;

        // A venue-less booking has no tenant, so no studio membership paid for it.
        if (payload.TenantId is null || payload.BookingId is null)
            return;

        var tenantId = new TenantId(payload.TenantId.Value);
        var booking = await _bookings.FindAsync(new BookingId(payload.BookingId.Value), tenantId, cancellationToken).ConfigureAwait(false);
        if (booking?.MembershipId is not { } membershipId)
            return;

        await _consume.HandleAsync(
                new ConsumeLateCancelVisitCommand(
                    tenantId, new MembershipId(membershipId), booking.Id.Value,
                    DateOnly.FromDateTime(_studioTime.ToDisplay(payload.OccurredAtUtc).Date),
                    booking.SubjectKind == BookingSubjectKind.Client ? new MembershipClientId(booking.ClientId.Value) : null),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record BookingCancelledPayload(GuidValue? TenantId, GuidValue? BookingId, DateTimeOffset OccurredAtUtc, bool WithoutRefund = false);

    private sealed record GuidValue(Guid Value);
}
