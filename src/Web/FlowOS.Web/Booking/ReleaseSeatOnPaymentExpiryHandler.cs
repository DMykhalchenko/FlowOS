using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Payments;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Booking;

// #3639 — PAYMENT EXPIRY FREED THE PAYMENT ROW AND LEFT THE SEAT HELD FOREVER.
//
// `Payment.Expire()` has always existed and always ran (ExpireStalePaymentsCommand, on a timer). It
// marked the row Expired and raised PaymentExpired. Nothing subscribed. Five of the six outbox
// consumers that existed before this react to a BOOKING event and touch Payments; none reacted to a
// PAYMENTS event and touched Booking — the pairing was one-directional (AGENTS.md). This is the first
// consumer to close it.
//
// Seat release is a TENANT POLICY question, not a mechanical one — owner ruling 2026-08-05 (#3639):
//   - Off / Optional: an unpaid booking is a legal state (the student may pay at the studio). An
//     expired ONLINE attempt is just "changed their mind about paying by card" and must never cost the
//     seat. No release, under any ExpirySeatPolicy.
//   - Required, ExpirySeatPolicy.ReleaseOnExpiry (the default): the only case this handler acts on.
//   - Required, HoldUntilClassStart / NotifyHostOnly: deliberately NOT implemented here — the ruling
//     describes them, but "hold until no-show" and "notify the host" are their own delivery mechanisms
//     with no existing analogue to reuse, and no tenant runs Required today (Синтез is Optional). Left
//     as a no-op rather than guessed at; follow-up tracked separately from this P1 fix.
//
// Lives here, on the event, rather than inside ExpireStalePaymentsHandler, for the same reason
// WaitlistPromotionOnCancellationHandler does: Payments must not reference Booking or Scheduling
// (module boundary), and this reaction needs both. Web is the composition root (#1904).
public sealed class ReleaseSeatOnPaymentExpiryHandler : IOutboxEventHandler
{
    private readonly GetPaymentTimingPolicyQueryHandler _timingPolicy;
    private readonly GetPaymentExpirySeatPolicyQueryHandler _seatPolicy;
    private readonly IBookingRepository _bookings;
    private readonly GetSlotsByIdsQueryHandler _slots;
    private readonly CancelBookingHandler _cancel;
    private readonly ILogger<ReleaseSeatOnPaymentExpiryHandler> _logger;

    public ReleaseSeatOnPaymentExpiryHandler(
        GetPaymentTimingPolicyQueryHandler timingPolicy,
        GetPaymentExpirySeatPolicyQueryHandler seatPolicy,
        IBookingRepository bookings,
        GetSlotsByIdsQueryHandler slots,
        CancelBookingHandler cancel,
        ILogger<ReleaseSeatOnPaymentExpiryHandler> logger)
    {
        _timingPolicy = timingPolicy;
        _seatPolicy = seatPolicy;
        _bookings = bookings;
        _slots = slots;
        _cancel = cancel;
        _logger = logger;
    }

    public string EventType => "FlowOS.Modules.Payments.Domain.Events.PaymentExpired";

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<PaymentExpiredPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.payment_expired_unreadable");

        // The event's OrderId carries the payment's ProviderOrderRef, which — for every checkout the
        // booking flow initiates (GenerateLiqPayCheckoutCommand.OrderId) — IS the booking's subject ref
        // (BookingPaymentOrderId.For). A subject ref this convention did not produce (a membership
        // payment, or a future non-booking one) parses false: nothing here to release.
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
        // waitlist offer (WaitlistPromotionOnCancellationHandler) and, since no payment ever completed,
        // no refund-owed row (PaymentRefundOwedOnBookingCancellationHandler no-ops with no Order).
        await _cancel.HandleAsync(
            new CancelBookingCommand(tenantId, booking.Id, slot.StartUtc, TimeSpan.Zero, "payment_expired"),
            cancellationToken).ConfigureAwait(false);

        _logger.LogInformation(
            "Seat released for booking {BookingId} after its online payment expired (tenant policy: Required + ReleaseOnExpiry).",
            bookingId);
    }

    private sealed record PaymentExpiredPayload(
        GuidValue TenantId, GuidValue PaymentId, string OrderId, DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}
