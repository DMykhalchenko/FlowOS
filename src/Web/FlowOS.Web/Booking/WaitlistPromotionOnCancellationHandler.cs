// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Booking;

// #2559 — CANCELLING A BOOKING NEVER OFFERED THE FREED SEAT TO ANYONE.
//
// `PromoteFromWaitlistHandler` has always existed and always worked: it walks the queue in position
// order, skips an entry whose membership has lapsed, and promotes the first one that still qualifies.
// It was registered in DI and CALLED BY NOBODY. `CancelBookingHandler` cancelled the booking, saved,
// and stopped. So every cancellation silently wasted its seat while people waited in a queue that
// could not move — a correctness defect wearing the costume of a missing feature, and one no test and
// no screenshot could see, because there was no button to press.
//
// It lives here, on the event, rather than inside `CancelBookingHandler`, for two reasons:
//
//   1. The capacity of the seat belongs to SCHEDULING, and Booking may not reach into it (AGENTS.md).
//      Web is the composition root — the one place the two modules are allowed to meet (#1904).
//   2. There are TWO cancellation paths today (the admin client and the Telegram adapter). A reaction
//      wired into both is a reaction that will one day be wired into only one of them.
//
// The second real cross-module reaction to travel by event rather than by hand (ADR-0015, after
// #2550's notification). It is only possible because `BookingCancelled` now says WHICH SEAT freed up:
// until this change it carried a booking id and a reason and nothing else, so there was nothing an
// answer could have been about.
public sealed class WaitlistPromotionOnCancellationHandler : IOutboxEventHandler
{
    private readonly PromoteFromWaitlistHandler _promote;
    private readonly GetClassAvailabilityQueryHandler _availability;
    private readonly IBookingRepository _bookings;

    public WaitlistPromotionOnCancellationHandler(
        PromoteFromWaitlistHandler promote,
        GetClassAvailabilityQueryHandler availability,
        IBookingRepository bookings)
    {
        _promote = promote;
        _availability = availability;
        _bookings = bookings;
    }

    public string EventType => typeof(FlowOS.Modules.Booking.Domain.Events.BookingCancelled).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<BookingCancelledPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.booking_cancelled_unreadable");

        // #6311 / DEC-119 — a venue-less booking serializes TenantId as JSON null. It has no studio and so no
        // waitlist to offer the seat to (the waitlist is tenant-scoped); returning leaves the message handled,
        // where dereferencing would throw and poison the message for every other subscriber of it.
        if (payload.TenantId is null)
        {
            // A payload with neither a tenant NOR a booking/slot is not a venue-less cancellation, it is an
            // unreadable one — that stays a failure so it is recorded and retried, not swallowed.
            if (payload.BookingId is null || payload.SlotId is null)
                throw new InvalidOperationException("outbox.booking_cancelled_unreadable");
            return;
        }

        // #7480 — a practitioner's class in a studio's hall: the booking is the student's actor under the hall's tenant. The waitlist is
        // the studio's own, keyed by CRM clients, and a seat in the practitioner's class is not the studio's to offer.
        if (payload.Subject is { Kind: FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind.PlatformActor })
            return;

        // #6591 — the class itself is cancelled, so there is no seat to offer anyone: promoting from the
        // waitlist here would invite a person to a class that will never happen.
        if (payload.ReasonCode == FlowOS.Modules.Booking.Domain.Entities.BookingCancellationReasons.ClassCancelled)
            return;

        // #7328 — the withdrawn booking of a walk-in is on a class already under way: nobody on the waitlist is invited to a seat
        // that was taken for a moment and given back while the class runs.
        if (payload.ReasonCode == FlowOS.Modules.Booking.Domain.Entities.BookingCancellationReasons.WalkInAdmissionFailed)
            return;

        var tenantId = new TenantId(payload.TenantId.Value);
        var slotId = new SlotId(payload.SlotId.Value);

        // Each module names the same slot in its own language — Booking's SlotId, Scheduling's
        // ScheduleSlotId. They carry the same guid and must not be merged: that separation IS the
        // module boundary the architecture tests enforce. For the same reason Scheduling cannot count
        // bookings itself and takes the count as a callback — and Web, the composition root, is the
        // one place allowed to hold both ends.
        var availability = await _availability
            .HandleAsync(
                new GetClassAvailabilityQuery(tenantId, new ScheduleSlotId(payload.SlotId.Value)),
                id => _bookings.CountConfirmedForSlotAsync(tenantId, new SlotId(id), cancellationToken),
                cancellationToken)
            .ConfigureAwait(false);

        // The slot is gone (deleted, or the event predates its slot). There is no seat to offer.
        if (availability is null)
            return;

        // Delivery is at-least-once, so this WILL sometimes see the same cancellation twice — and the
        // seat it frees must still be offered only once. THE BOOKING ID IS WHAT MAKES THAT TRUE (#2575):
        // the promotion records which cancellation it answered, under a unique index, so a replay finds
        // the seat already answered and promotes nobody.
        //
        // This comment used to claim a replay was harmless because `TryPromote` refuses an entry that is
        // not Queued. It is not: that guard stops the SAME person being promoted twice and says nothing
        // about the NEXT one — and since a promotion takes no seat (it is not held), the replay still saw
        // a free place and promoted the next person in line, marking them Promoted for a seat someone
        // else had already been offered and dropping them out of the queue for good. Reading the code
        // said it was safe; running it against a database said otherwise.
        await _promote
            .HandleAsync(
                new PromoteFromWaitlistCommand(
                    tenantId, slotId, availability.Capacity, availability.StartUtc, new BookingId(payload.BookingId.Value)),
                cancellationToken)
            .ConfigureAwait(false);
    }

    // The event's own shape, as JSON. Value objects serialise as { "Value": "<guid>" }.
    private sealed record BookingCancelledPayload(
        GuidValue? TenantId,
        GuidValue BookingId,
        GuidValue ClientId,
        GuidValue SlotId,
        DateTimeOffset OccurredAtUtc,
        string ReasonCode,
        BookingSubjectPayload? Subject = null);

    private sealed record BookingSubjectPayload(FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind Kind, Guid Id);

    private sealed record GuidValue(Guid Value);
}
