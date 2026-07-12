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

    public string EventType => "FlowOS.Modules.Booking.Domain.Events.BookingCancelled";

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<BookingCancelledPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.booking_cancelled_unreadable");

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

        // Delivery is at-least-once, so this WILL sometimes see the same cancellation twice. A replay
        // is safe without a guard here: the handler re-counts confirmed bookings against capacity and
        // returns null when the seat is no longer free, and `TryPromote` refuses an entry that is not
        // Queued. So the second run promotes nobody rather than promoting a second person — the
        // idempotency lives in the aggregate's own transition, which is where it can actually be
        // enforced, not in a check up here that races.
        await _promote
            .HandleAsync(new PromoteFromWaitlistCommand(tenantId, slotId, availability.Capacity), cancellationToken)
            .ConfigureAwait(false);
    }

    // The event's own shape, as JSON. Value objects serialise as { "Value": "<guid>" }.
    private sealed record BookingCancelledPayload(
        GuidValue TenantId,
        GuidValue BookingId,
        GuidValue ClientId,
        GuidValue SlotId,
        DateTimeOffset OccurredAtUtc,
        string ReasonCode);

    private sealed record GuidValue(Guid Value);
}
