// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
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
/// #3639 / #3832 — the online payment holding a seat ended with no money, so the seat goes back to the
/// class. Shared by every way that can happen; the subclasses supply only the event type and the reason
/// code recorded on the cancellation.
/// </summary>
/// <remarks>
/// <para><b>#3639 — the original hole.</b> <c>Payment.Expire()</c> has always existed and always ran
/// (<c>ExpireStalePaymentsCommand</c>, on a timer). It marked the row Expired and raised
/// <c>PaymentExpired</c>. Nothing subscribed. Five of the six outbox consumers that existed before it
/// reacted to a BOOKING event and touched Payments; none reacted to a PAYMENTS event and touched Booking
/// — the pairing was one-directional (AGENTS.md). <c>ReleaseSeatOnPaymentExpiryHandler</c> closed it.</para>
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
/// or expired ONLINE attempt is just "not paying by card" and must never cost the seat, under any
/// <c>ExpirySeatPolicy</c>.</item>
/// <item>Required + <c>ReleaseOnExpiry</c> (the default): the only case these handlers act on.</item>
/// <item>Required + <c>HoldUntilClassStart</c> / <c>NotifyHostOnly</c>: deliberately NOT implemented — the
/// ruling describes them, but "hold until no-show" and "notify the host" are their own delivery mechanisms
/// with no existing analogue to reuse, and no tenant runs Required today. Left as a no-op rather than
/// guessed at.</item>
/// </list></para>
///
/// <para>Lives in Web, on the event, rather than inside the Payments handlers, for the same reason
/// <c>WaitlistPromotionOnCancellationHandler</c> does: Payments must not reference Booking or Scheduling
/// (module boundary), and this reaction needs both. Web is the composition root (#1904).</para>
/// </remarks>
public abstract class SeatReleaseOnPaymentAbandonmentHandler : IOutboxEventHandler
{
    private readonly GetPaymentTimingPolicyQueryHandler _timingPolicy;
    private readonly GetPaymentExpirySeatPolicyQueryHandler _seatPolicy;
    private readonly IBookingRepository _bookings;
    private readonly GetSlotsByIdsQueryHandler _slots;
    private readonly CancelBookingHandler _cancel;
    private readonly IOrderRepository _orders;
    private readonly IPaymentRepository _payments;
    private readonly ILogger _logger;

    protected SeatReleaseOnPaymentAbandonmentHandler(
        GetPaymentTimingPolicyQueryHandler timingPolicy,
        GetPaymentExpirySeatPolicyQueryHandler seatPolicy,
        IBookingRepository bookings,
        GetSlotsByIdsQueryHandler slots,
        CancelBookingHandler cancel,
        IOrderRepository orders,
        IPaymentRepository payments,
        ILogger logger)
    {
        _timingPolicy = timingPolicy;
        _seatPolicy = seatPolicy;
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

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<PaymentOutcomePayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.payment_outcome_unreadable");

        // The event's OrderId carries the payment's ProviderOrderRef, which — for every checkout the
        // booking flow initiates (GenerateLiqPayCheckoutCommand.OrderId) — IS the booking's subject ref
        // (BookingPaymentOrderId.For). A subject ref this convention did not produce (a membership
        // payment, or a future non-booking one) parses false: nothing here to release. Every consumer sees
        // every payment, so "not mine" is the ordinary answer here, not an error.
        if (!BookingPaymentOrderId.TryParseBookingId(payload.OrderId, out var bookingId))
            return;

        var tenantId = new TenantId(payload.TenantId.Value);

        var timing = await _timingPolicy
            .HandleAsync(new GetPaymentTimingPolicyQuery(tenantId), cancellationToken)
            .ConfigureAwait(false);
        if (timing != PaymentTimingPolicy.Required)
            return;

        var seatPolicy = await _seatPolicy
            .HandleAsync(new GetPaymentExpirySeatPolicyQuery(tenantId), cancellationToken)
            .ConfigureAwait(false);
        if (seatPolicy != PaymentExpirySeatPolicy.ReleaseOnExpiry)
            return;

        var booking = await _bookings
            .FindAsync(new BookingId(bookingId), tenantId, cancellationToken)
            .ConfigureAwait(false);

        // Already gone (cancelled by the student, or a reschedule moved it on), or never confirmed:
        // nothing to release. At-least-once delivery makes this the normal replay case, not an error.
        if (booking is null || booking.Status != BookingStatus.Confirmed)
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

        // The class start is a FACT OF THE SLOT (BookingAdminClient's own rule) — resolved, never typed.
        var slots = await _slots
            .HandleAsync(new GetSlotsByIdsQuery(tenantId, [booking.SlotId.Value]), cancellationToken)
            .ConfigureAwait(false);
        var slot = slots.FirstOrDefault();
        if (slot is null)
            return;

        // A system release, not the student's own cancellation — it waives the cancellation window the
        // same way RescheduleClient's system-driven cancel does (TimeSpan.Zero), so it can still act
        // right up to class start. BookingCancelled then does the rest through the existing chain: the
        // waitlist offer (WaitlistPromotionOnCancellationHandler) and — since the gate above has already
        // established that nothing settled this order — PaymentRefundOwedOnBookingCancellationHandler
        // VOIDS it rather than stamping a refund obligation. That void is not a formality: an order with
        // no outstanding balance reads as settled (OutstandingKopecks returns 0 when voided), which is why
        // the seat and the order have to go together or not at all.
        await _cancel.HandleAsync(
            new CancelBookingCommand(tenantId, booking.Id, slot.StartUtc, TimeSpan.Zero, ReasonCode),
            cancellationToken).ConfigureAwait(false);

        _logger.LogInformation(
            "Seat released for booking {BookingId} after {EventType} ({ReasonCode}); tenant policy: Required + ReleaseOnExpiry.",
            bookingId, EventType, ReasonCode);
    }

    // The failure events carry an extra FailureCode, and MonobankPaymentFailed an InvoiceId too;
    // System.Text.Json ignores members the target does not declare, so one payload type reads all four.
    // The fields they all share are the ones this needs.
    private sealed record PaymentOutcomePayload(
        GuidValue TenantId, GuidValue PaymentId, string OrderId, DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}
