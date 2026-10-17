// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Web.Booking;

namespace FlowOS.Web.Telegram;

// #4596 — the fourth template key of #4504, and the one #4530 could not wire: OpenPlaceAvailable renders
// «Звільнилось місце» — a place FREED UP on a class — and no Scheduling event says that. A seat is freed in
// BOOKING, and it is freed by exactly one event: BookingCancelled. The two automatic release paths
// (ReleaseSeatOnPaymentExpiryHandler, ReleaseSeatOnAbandonmentLapseHandler) do not have events of their
// own — both end in CancelBookingCommand — so one subscriber here covers the host's cancellation, the
// student's, and the lapse of an unpaid hold.
//
// WHICH CANCELLATIONS ANNOUNCE (the decision this task existed to pin). Two gates, and they are the whole
// rule:
//
//   1. THE CLASS WAS FULL AND IS NOT NOW. Announcing every cancellation turns a client group into a
//      booking log, and the template does not claim "someone cancelled" — it claims a place became
//      available, which is only news for a class nobody could get into. A booking is Confirmed from
//      creation (CreateBookingHandler confirms before it saves; an unpaid hold is a Confirmed booking,
//      which is what makes it a HELD seat), so one cancellation moves the confirmed count by exactly one:
//      a count of Capacity - 1 after the commit means it was Capacity before it. That equality is also
//      what makes a redelivery quiet once the seat is taken again — at-least-once delivery is not
//      otherwise defended against here, matching the three #4530 handlers.
//   2. THE CLASS IS STILL OPEN FOR BOOKING. The fan-out's own guard asks whether the slot is a DRAFT,
//      which is exact for the three Scheduling triggers — none of them can fire on a class that is already
//      cancelled. A Booking event can: CancelSlotHandler does NOT cascade-cancel the bookings on a class
//      it cancels, so an unpaid hold on that class lapsing afterwards (or a client cancelling by hand)
//      raises BookingCancelled for a class that no longer exists — and «Звільнилось місце» would invite a
//      room to take a seat at it. Status == BookingOpen answers Draft and Cancelled in one, which is why
//      this reads the status rather than negating the one value it happened to think of.
//   3. THE SEAT IS NOT ALREADY SPOKEN FOR. WaitlistPromotionOnCancellationHandler consumes this same
//      event and is registered ahead of this one, so by now the freed seat may have been OFFERED to the
//      first eligible person in the queue. A promotion takes no seat (owner ruling 2026-07-12), so the
//      count above still reads free — and announcing it would race a room full of people against the one
//      person who was promised it. The offer is recorded against the cancelled booking id (#2575), which
//      is what makes "was THIS seat answered" a question with an exact answer rather than "is anyone
//      waiting": a queue whose every entry was skipped for a lapsed membership promotes nobody, and that
//      seat IS free for the room.
//
// A KNOWN, DELIBERATE LIMIT: SEVERAL SEATS FREEING AT ONCE SAY NOTHING. The drainer reads a batch of
// messages against a database where every cancellation in that batch has already committed, so each one
// reads the FINAL count — two cancellations on a full class in one 5s tick both see Capacity - 2 and gate
// 1 refuses both (ExpireStalePaymentsCommand's sweep is the realistic producer). The event carries no
// "was full before" fact and nothing records one, so the choice is between under-announcing and
// over-announcing, and for a client-facing group silence is the safe direction: a place that was never
// free is a message people act on and cannot un-read. Pinned by a test rather than left to be discovered.
//
// The class facts come from Scheduling through StudioAnnouncementFanOut, which also holds the draft guard,
// the already-started guard, the Active-channel filter, and the class-facts-only parameters build. Nothing
// about the person who cancelled — booking id, client id, actor id — is passed to it: the ids read here
// choose WHETHER to speak and never reach WHAT is said.
public sealed class BookingCancelledStudioAnnouncementHandler : IOutboxEventHandler
{
    private readonly StudioAnnouncementFanOut _fanOut;
    private readonly GetClassAvailabilityQueryHandler _availability;
    private readonly IBookingRepository _bookings;
    private readonly IWaitlistRepository _waitlist;
    private readonly SlotStartLookup _slotFacts;
    private readonly ILogger<BookingCancelledStudioAnnouncementHandler> _logger;

    public BookingCancelledStudioAnnouncementHandler(
        StudioAnnouncementFanOut fanOut,
        GetClassAvailabilityQueryHandler availability,
        IBookingRepository bookings,
        IWaitlistRepository waitlist,
        SlotStartLookup slotFacts,
        ILogger<BookingCancelledStudioAnnouncementHandler> logger)
    {
        _fanOut = fanOut;
        _availability = availability;
        _bookings = bookings;
        _waitlist = waitlist;
        _slotFacts = slotFacts;
        _logger = logger;
    }

    public string EventType => typeof(FlowOS.Modules.Booking.Domain.Events.BookingCancelled).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        try
        {
            // Inside the try, deliberately. A malformed payload throws out of Deserialize, and a throw from
            // here is not a private failure: the drainer marks the message failed and REPLAYS it, re-running
            // every earlier subscriber of BookingCancelled — the waitlist offer and the refund obligation —
            // up to five times. That is precisely the coupling the catch below exists to prevent, so it must
            // cover the read as well as the send.
            var payload = JsonSerializer.Deserialize<BookingCancelledPayload>(message.Payload);

            // Reported, not thrown: an unreadable payload would otherwise be indistinguishable in the log
            // from a delivered announcement, and it is the one failure this consumer must still report.
            // #6311 / DEC-119 — a venue-less booking serializes TenantId as JSON null: no studio to announce
            // an open place for. That is the expected shape of one, not an unreadable payload, so it must not
            // reach the LogError below.
            if (payload is { TenantId: null, SlotId: not null, BookingId: not null })
                return;

            if (payload?.TenantId is null || payload.SlotId is null || payload.BookingId is null)
            {
                _logger.LogError(
                    "Outbox message {OutboxId} carries no readable TenantId/SlotId/BookingId; announcement " +
                    "{TemplateKey} cannot be composed", message.Id, TelegramAnnouncementTemplateKey.OpenPlaceAvailable);
                return;
            }

            // #7328 — no «a place is open» for a seat a walk-in held for a moment on a class already under way.
            if (payload.ReasonCode == FlowOS.Modules.Booking.Domain.Entities.BookingCancellationReasons.WalkInAdmissionFailed)
                return;

            var tenantId = new TenantId(payload.TenantId.Value);
            var slotId = new SlotId(payload.SlotId.Value);

            // Each module names the same slot in its own language — Booking's SlotId, Scheduling's
            // ScheduleSlotId — and Web is the one place allowed to hold both ends (#1904). Scheduling
            // cannot count bookings itself, which is why the count arrives as a callback.
            var availability = await _availability
                .HandleAsync(
                    new GetClassAvailabilityQuery(tenantId, new ScheduleSlotId(payload.SlotId.Value)),
                    id => _bookings.CountConfirmedForSlotAsync(tenantId, new SlotId(id), cancellationToken),
                    cancellationToken)
                .ConfigureAwait(false);

            // The slot is gone. There is no class to announce a place on; the fan-out would say the same,
            // one query later.
            if (availability is null)
                return;

            if (availability.BookedCount != availability.Capacity - 1)
            {
                _logger.LogDebug(
                    "Slot {SlotId} is at {Booked}/{Capacity} after the cancellation; the class was not full, " +
                    "announcement {TemplateKey} suppressed",
                    slotId.Value, availability.BookedCount, availability.Capacity,
                    TelegramAnnouncementTemplateKey.OpenPlaceAvailable);
                return;
            }

            // Gate 2 — see the header. FindBookingFactsAsync answers from the aggregate's own Status, and
            // fail-closed on a slot this tenant does not have.
            var facts = await _slotFacts
                .FindBookingFactsAsync(tenantId, payload.SlotId.Value, cancellationToken)
                .ConfigureAwait(false);

            if (facts is not { IsBookingOpen: true })
            {
                _logger.LogDebug(
                    "Slot {SlotId} is not open for booking; announcement {TemplateKey} suppressed",
                    slotId.Value, TelegramAnnouncementTemplateKey.OpenPlaceAvailable);
                return;
            }

            var promoted = await _waitlist
                .FindPromotedForBookingAsync(tenantId, new BookingId(payload.BookingId.Value), cancellationToken)
                .ConfigureAwait(false);

            if (promoted is not null)
            {
                _logger.LogDebug(
                    "The seat freed on slot {SlotId} was offered to the waitlist; announcement {TemplateKey} " +
                    "suppressed", slotId.Value, TelegramAnnouncementTemplateKey.OpenPlaceAvailable);
                return;
            }

            await _fanOut.AnnounceAsync(
                tenantId,
                new ScheduleSlotId(payload.SlotId.Value),
                TelegramAnnouncementTemplateKey.OpenPlaceAvailable,
                wasPublished: null,
                message.Id,
                cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // A shutdown mid-drain is not a handler failure. Swallowing it would stamp the message handled
            // and lose the announcement for a reason that has nothing to do with it.
            throw;
        }
        catch (Exception ex)
        {
            // OutboxDrainer runs every subscriber of a message inside one try, and BookingCancelled carries
            // the two that matter more than this one: the waitlist offer and the refund obligation
            // (PaymentRefundOwedOnBookingCancellationHandler). A group not hearing about a freed seat is a
            // bad day; a refund silently not recorded is worse. So this catches, logs, and lets the drain
            // continue — the same rule as StudioAnnouncementHandlerBase.
            _logger.LogError(
                ex,
                "Could not announce {TemplateKey} to the studio's Telegram groups for outbox message " +
                "{OutboxId}. Swallowed deliberately: this must not gate the waitlist and refund subscribers " +
                "that share this event.",
                TelegramAnnouncementTemplateKey.OpenPlaceAvailable, message.Id);
        }
    }

    // The event's own shape, as JSON. Value objects serialise as { "Value": "<guid>" }. ClientId is on the
    // event and is deliberately NOT read: this consumer has no use for who cancelled, and a field nobody
    // declares cannot be passed on by accident.
    private sealed record BookingCancelledPayload(
        GuidValue? TenantId, GuidValue? BookingId, GuidValue? SlotId, DateTimeOffset OccurredAtUtc, string? ReasonCode);

    private sealed record GuidValue(Guid Value);
}
