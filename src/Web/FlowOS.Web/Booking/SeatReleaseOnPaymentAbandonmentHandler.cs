// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Payments;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Booking;

/// <summary>
/// #3639 / #3832 / #5566 — the online payment holding a seat ended with no money, so the seat goes back to
/// the class. Shared by every way that can happen; the subclasses supply the event type, the reason code
/// recorded on the cancellation, and — where the envelope differs — how to read the booking out of it.
/// </summary>
/// <remarks>
/// <para><b>#3639 — the original hole.</b> <c>Payment.Expire()</c> has always existed and always ran
/// (<c>ExpireStalePaymentsCommand</c>, on a timer). It marked the row Expired and raised
/// <c>PaymentExpired</c>. Nothing subscribed. Five of the six outbox consumers that existed before it
/// reacted to a BOOKING event and touched Payments; none reacted to a PAYMENTS event and touched Booking
/// — the pairing was one-directional (AGENTS.md). <c>ReleaseSeatOnPaymentExpiryHandler</c> closed it.</para>
///
/// <para><b>#5566 — and the door that has no payment row at all.</b> Both routes above are events raised BY
/// a Payment, and both sweeps that raise them are predicates over <c>payments.payments</c>. A booking whose
/// checkout never started has no row for either to be true of — book-then-pay reserves the seat first — so
/// the seat was held forever with an order owing money and nothing that would ever re-examine it. Reached
/// through <c>Order.LapseWithoutAttempt</c> instead; see <see cref="ReleaseSeatOnOrderUnattemptedHandler"/>.</para>
///
/// <para><b>#3832 — the same hole, three more doors.</b> Subscribing the TIMEOUT alone covered the client
/// who walked away and missed the client whose card was REFUSED: <c>MarkFailed</c> /
/// <c>MarkFailedByMonobank</c> / <c>MarkPosChargeFailed</c> raise their own events and reached no
/// subscriber on the booking side. Nor could the timer rescue those rows — <c>Payment.Expire()</c> requires
/// <c>Pending</c> (Payment.cs:168) and a refused row is <c>Failed</c>, so <c>PaymentExpired</c> is never
/// raised for it and the seat is held against class capacity forever. Same shape as #3830 one module over,
/// and that guard is membership-scoped by construction, so it stays green through this.</para>
///
/// <para><b>A refusal releases on the same terms as a timeout, not stricter ones.</b> The tenant setting is
/// named for the expiry case but answers the general question — "an online attempt ended with no money:
/// does the seat go?" — and its three values describe the seat's disposition, not the manner of the ending.
/// A refusal is if anything the firmer signal of the two (the client asked and the bank said no, rather
/// than drifting off), so a tenant who releases on a lapse releases on a refusal; one who holds, holds.</para>
///
/// <para>Seat release is a TENANT POLICY question, not a mechanical one — owner ruling 2026-08-05 (#3639):
/// <list type="bullet">
/// <item>Off / Optional: an unpaid booking is a legal state (the student may pay at the studio). A failed
/// or expired ONLINE attempt is just "not paying by card" and must never cost the seat.</item>
/// <item>Required: the seat is released (the only case these handlers act on). The ruling's two other seat
/// policies, hold until class start and notify the host, were removed by the owner on 29.10 (#9065): nothing
/// could set them and nothing implemented them.</item>
/// </list></para>
///
/// <para>Lives in Web, on the event, rather than inside the Payments handlers, for the same reason
/// <c>WaitlistPromotionOnCancellationHandler</c> does: Payments must not reference Booking or Scheduling
/// (module boundary), and this reaction needs both. Web is the composition root (#1904).</para>
/// </remarks>
public abstract class SeatReleaseOnPaymentAbandonmentHandler : IOutboxEventHandler
{
    private readonly GetPaymentTimingPolicyQueryHandler _timingPolicy;
    private readonly GetPractitionerPaymentPolicyQueryHandler _practitionerPolicy;
    private readonly IBookingRepository _bookings;
    private readonly GetSlotsByIdsQueryHandler _slots;
    private readonly CancelBookingHandler _cancel;
    private readonly IOrderRepository _orders;
    private readonly IPaymentRepository _payments;
    private readonly ILogger _logger;

    protected SeatReleaseOnPaymentAbandonmentHandler(
        GetPaymentTimingPolicyQueryHandler timingPolicy,
        GetPractitionerPaymentPolicyQueryHandler practitionerPolicy,
        IBookingRepository bookings,
        GetSlotsByIdsQueryHandler slots,
        CancelBookingHandler cancel,
        IOrderRepository orders,
        IPaymentRepository payments,
        ILogger logger)
    {
        _timingPolicy = timingPolicy;
        _practitionerPolicy = practitionerPolicy;
        _bookings = bookings;
        _slots = slots;
        _cancel = cancel;
        _orders = orders;
        _payments = payments;
        _logger = logger;
    }

    public abstract string EventType { get; }

    /// <summary>The reason recorded on the cancelled booking, so the roster says which ending it was.</summary>
    protected abstract string ReasonCode { get; }

    /// <summary>
    /// Whether ANY settlement row against the booking's order calls this event off — true only for the
    /// route whose premise is that none was ever created (#5566). An outcome route leaves this false: there
    /// a sibling row is ordinary, and the two gates on settlement and on a live Pending attempt are the
    /// right question.
    /// </summary>
    protected virtual bool DisqualifiedByAnyAttempt => false;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        if (!TryReadSubject(message.Payload, out var tenantId, out var bookingId))
            return;

        var booking = await _bookings
            .FindAsync(new BookingId(bookingId), tenantId, cancellationToken)
            .ConfigureAwait(false);

        // Already gone (cancelled by the student, or a reschedule moved it on), or never confirmed:
        // nothing to release. At-least-once delivery makes this the normal replay case, not an error.
        if (booking is null || booking.Status != BookingStatus.Confirmed)
            return;

        // The class start is a FACT OF THE SLOT (BookingAdminClient's own rule) — resolved, never typed.
        var slots = await _slots
            .HandleAsync(new GetSlotsByIdsQuery(tenantId, [booking.SlotId.Value]), cancellationToken)
            .ConfigureAwait(false);
        var slot = slots.FirstOrDefault();
        if (slot is null)
            return;

        // #11745 — a class a teacher owns takes her own timing first, the hall's when she has set none.
        PaymentTimingPolicy? own = null;
        if (slot.PractitionerOwnerActorId is { } teacher)
        {
            own = (await _practitionerPolicy
                .HandleAsync(new GetPractitionerPaymentPolicyQuery(new PlatformActorId(teacher)), cancellationToken)
                .ConfigureAwait(false)).TimingPolicy;
        }

        var timing = own ?? await _timingPolicy
            .HandleAsync(new GetPaymentTimingPolicyQuery(tenantId), cancellationToken).ConfigureAwait(false);

        if (timing != PaymentTimingPolicy.Required)
            return;

        // THIS EVENT IS ABOUT ONE ATTEMPT; THE SEAT ANSWERS TO THE ORDER. A failed attempt does not mean
        // the class is unpaid, and cancelling on the attempt alone destroys money the studio legitimately
        // holds — BookingCancelled reaches PaymentRefundOwedOnBookingCancellationHandler, which either
        // voids the order or stamps RefundOwed on every settled row.
        //
        // Two live interleavings, both ordinary rather than exotic:
        //   - the online card was declined and the student paid AT THE DESK (a Cash settlement on the same
        //     order). The Failed row still drains, and without this check the paid booking is cancelled and
        //     the cash marked owed back.
        //   - the student pressed pay again and the retry is still Pending when this drains
        //     (OutboxDrainWorker polls on an interval). Order.Void succeeds against a merely-Pending
        //     sibling, so the later success lands on a voided order — charged, cancelled, refund owed.
        //
        // Read through the ORDER, not the payment: the attempts under a booking are siblings on one order
        // (ADR-0017), and a retry mints its own provider ref (#3655), so the failed row cannot see them.
        var subjectRef = BookingPaymentOrderId.For(bookingId);
        var order = await _orders.FindBySubjectRefAsync(tenantId, subjectRef, cancellationToken).ConfigureAwait(false);

        if (order is not null && order.CurrentSubjectRef == subjectRef)
        {
            var attempts = await _payments.GetByOrderAsync(order.Id, tenantId, cancellationToken).ConfigureAwait(false);

            // #5566 — for a route whose whole premise is that NOTHING was ever attempted, any row at all
            // disqualifies the event, which is stricter than the two gates below and deliberately so. Those
            // two are right for an OUTCOME trigger, where a Failed sibling is just another ending; here a
            // Failed row means the client reached a checkout AFTER the sweep measured its absence, and
            // cancelling on it walks straight through the #3845 grace window that exists so a refused client
            // can reach for a second card. The premise is an absence, and an absence can stop being true
            // between the sweep's SELECT and this drain.
            if (DisqualifiedByAnyAttempt && attempts.Count > 0)
            {
                _logger.LogInformation(
                    "Ignoring {EventType} for booking {BookingId}: a payment was attempted after the sweep measured none.",
                    EventType, bookingId);
                return;
            }

            // Settled by anything — a charge that landed, cash at the desk, a comp. The class is paid for
            // (or forgiven); the seat is not this handler's to take.
            if (order.IsSettled(attempts.Select(SettlementLine.From)))
            {
                _logger.LogInformation(
                    "Ignoring {EventType} for booking {BookingId}: its order is already settled.",
                    EventType, bookingId);
                return;
            }

            // A sibling attempt is still in flight. The seat belongs to that attempt until IT ends — and
            // when it does, its own event brings us back here.
            if (attempts.Any(p => p.Status is PaymentStatus.Pending))
            {
                _logger.LogInformation(
                    "Ignoring {EventType} for booking {BookingId}: another payment attempt on its order is still pending.",
                    EventType, bookingId);
                return;
            }
        }

        // #5566 — the class has already started, so there is no seat left to give back. This is a guard
        // against a THROW, not merely wasted work: Booking.Cancel refuses past its deadline
        // (`booking.cancellation_window_expired`). Since #5262 OutboxDrainer wraps each subscriber
        // separately, so a throw here does NOT stop its co-subscribers running — what it costs is the ROW:
        // Attempts/LastError live on the message, not on a (message, handler) pair, so it is retried to
        // MaxAttempts re-invoking every handler and then abandoned for all of them. Reachable on all three
        // routes — a payment TTL outlives a class booked minutes before it starts — and CERTAIN on the
        // unattempted route, whose first ticks after deploy announce the whole back-history of orders that
        // were never paid online.
        if (slot.StartUtc < DateTimeOffset.UtcNow)
        {
            _logger.LogInformation(
                "Ignoring {EventType} for booking {BookingId}: its class has already started.",
                EventType, bookingId);
            return;
        }

        // A system release, not the student's own cancellation — it waives the cancellation window the
        // same way RescheduleClient's system-driven cancel does (TimeSpan.Zero), so it can still act
        // right up to class start. BookingCancelled then does the rest through the existing chain: the
        // waitlist offer (WaitlistPromotionOnCancellationHandler) and — since the gate above has already
        // established that nothing settled this order — PaymentRefundOwedOnBookingCancellationHandler
        // VOIDS it rather than stamping a refund obligation. That void is not a formality: an order with
        // no outstanding balance reads as settled (OutstandingKopecks returns 0 when voided), which is why
        // the seat and the order have to go together or not at all.
        // #5566 — the guard above narrows this race; it cannot close it. CancelBookingHandler reads the
        // clock again, so a class that starts in the microseconds between the two reads still refuses, and
        // the deadline is the class start exactly. Caught by its own message rather than broadly: any OTHER
        // domain refusal here is a real defect and must still poison the row loudly.
        try
        {
            await _cancel.HandleAsync(
                new CancelBookingCommand(tenantId, booking.Id, slot.StartUtc, TimeSpan.Zero, ReasonCode),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message == "booking.cancellation_window_expired")
        {
            _logger.LogInformation(
                "Ignoring {EventType} for booking {BookingId}: its class started while this was being handled.",
                EventType, bookingId);
            return;
        }

        _logger.LogInformation(
            "Seat released for booking {BookingId} after {EventType} ({ReasonCode}); tenant policy: Required + ReleaseOnExpiry.",
            bookingId, EventType, ReasonCode);
    }

    /// <summary>
    /// The tenant and the booking this event is about, or false when the event is not about a booking at
    /// all. The default reads a payment OUTCOME envelope, which is what three of the four abandonment
    /// routes carry; #5566's route has no payment to name and overrides it.
    /// </summary>
    protected virtual bool TryReadSubject(string payload, out TenantId tenantId, out Guid bookingId)
    {
        var outcome = JsonSerializer.Deserialize<PaymentOutcomePayload>(payload)
            ?? throw new InvalidOperationException("outbox.payment_outcome_unreadable");

        tenantId = new TenantId(outcome.TenantId.Value);

        // The event's OrderId carries the payment's ProviderOrderRef, which — for every checkout the
        // booking flow initiates (GenerateLiqPayCheckoutCommand.OrderId) — IS the booking's subject ref
        // (BookingPaymentOrderId.For). A subject ref this convention did not produce (a membership
        // payment, or a future non-booking one) parses false: nothing here to release. Every consumer sees
        // every payment, so "not mine" is the ordinary answer here, not an error.
        return BookingPaymentOrderId.TryParseBookingId(outcome.OrderId, out bookingId);
    }

    // The failure events carry an extra FailureCode, and MonobankPaymentFailed an InvoiceId too;
    // System.Text.Json ignores members the target does not declare, so one payload type reads all four.
    // The fields they all share are the ones this needs.
    private sealed record PaymentOutcomePayload(
        GuidValue TenantId, GuidValue PaymentId, string OrderId, DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}
