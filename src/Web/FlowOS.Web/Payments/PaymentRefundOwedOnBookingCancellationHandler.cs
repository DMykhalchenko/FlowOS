// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Payments.Domain.Aggregates;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

// DEC-069 (#3415) — cancelling a paid booking left the money kept with nothing recording it was owed
// back: BookingCancelled had exactly one subscriber (the waitlist promotion) and nothing on the money
// side reacted. This is that missing consumer. No provider-side refund call is made here — that is
// #3419's scope; this only records the obligation and lets it surface on the host money view
// (PaymentsFeedSource, which already reads every status in its window).
//
// BookingPaymentOrderId.For(bookingId) is the only link between the two aggregates — no FK, by design
// (module boundary) — the same convention BookingPage's post-checkout return and EventDetail's resume
// already rely on (#3402).
public sealed class PaymentRefundOwedOnBookingCancellationHandler : IOutboxEventHandler
{
    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly SettleRefundHandler _settleRefund;
    private readonly ILogger<PaymentRefundOwedOnBookingCancellationHandler> _logger;

    public PaymentRefundOwedOnBookingCancellationHandler(
        IPaymentRepository payments, IOrderRepository orders, SettleRefundHandler settleRefund,
        ILogger<PaymentRefundOwedOnBookingCancellationHandler> logger)
    {
        _payments = payments;
        _orders = orders;
        _settleRefund = settleRefund;
        _logger = logger;
    }

    public string EventType => typeof(FlowOS.Modules.Booking.Domain.Events.BookingCancelled).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<BookingCancelledPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.booking_cancelled_unreadable");

        // #6311 / DEC-119 — a venue-less booking serializes TenantId as JSON null. Payments stays
        // tenant-required (DEC-107) and OrderOnBookingConfirmedHandler never provisions an order for one, so
        // there is no money to owe back; see that handler for why this returns rather than throws.
        if (payload.TenantId is null)
        {
            // A payload with neither a tenant NOR a booking/slot is not a venue-less cancellation, it is an
            // unreadable one — that stays a failure so it is recorded and retried, not swallowed.
            if (payload.BookingId is null || payload.SlotId is null)
                throw new InvalidOperationException("outbox.booking_cancelled_unreadable");
            return;
        }

        var tenantId = new TenantId(payload.TenantId.Value);
        var subjectRef = BookingPaymentOrderId.For(payload.BookingId.Value);

        // ADR-0017 — the booking key is the order's SUBJECT reference, not a payment's provider-facing one:
        // this handler is the single call site that reaches the money through the booking convention rather
        // than through an identifier a provider gave us.
        var order = await _orders.FindBySubjectRefAsync(tenantId, subjectRef, cancellationToken).ConfigureAwait(false);

        // No order ever existed for this booking (unpaid, or a trial) — nothing to owe back.
        if (order is null)
            return;

        // #3443 — the subject list is APPEND-ONLY, so a rescheduled order is still found by the booking it
        // no longer covers. That trail is deliberate (#3444 reaches this money from the cancelled key), but
        // it makes "an order exists for this booking" the wrong question here: a reschedule cancels the
        // original booking a moment after moving its order to the successor, so answering that question
        // would stamp a refund obligation on money the studio is legitimately holding for a class the
        // student is still coming to. What the order stands for NOW is the one that decides.
        if (order.CurrentSubjectRef != subjectRef)
            return;

        var settlements = await _payments.GetByOrderAsync(order.Id, tenantId, cancellationToken).ConfigureAwait(false);
        var now = DateTimeOffset.UtcNow;

        // #3684 — nothing has ever settled this order (no Completed/Accepted row of ANY kind — a Comp or
        // WriteOff row already closes the order legitimately with no money involved, and that is a
        // different, already-correct fact this handler must leave alone). Cancelling the booking removes
        // the obligation entirely: void it rather than leaving a debt behind that no live checkout can
        // settle and no client owes. `Void` mirrors this same check, so it never refuses here; it is itself
        // idempotent, so a replay is safe.
        // #12298 — a charge owed back for the difference only still pays for this booking: it counts as settled, and the rest of it becomes owed below.
        var everSettled = settlements.Any(p => p.Status is PaymentStatus.Completed or PaymentStatus.Accepted || p.IsOwedInPart);
        if (!everSettled)
        {
            order.Void(settlements.Select(SettlementLine.From), "booking.cancelled", now);
            await _orders.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            // #10905 — «why was my order voided» (prod 19.11: the student cancelled while a payment attempt was in flight): the attempts still Pending
            // here are NOT refused by Void, and a late settlement on one of them becomes RefundOwed by its own handler.
            _logger.LogInformation(
                "Booking {BookingId} cancelled: order {OrderId} (tenant {TenantId}) had no settled payment and was voided; {PendingAttempts} payment attempt(s) still Pending on it ({PendingIds}).",
                payload.BookingId.Value, order.Id.Value, tenantId.Value,
                settlements.Count(p => p.Status is PaymentStatus.Pending), string.Join(',', settlements.Where(p => p.Status is PaymentStatus.Pending).Select(p => p.Id.Value)));
            return;
        }

        // #7486 / DEC-277 item 5 — the merge of two clients cancelled the duplicate of a class the person is still coming to: the payment is KEPT, no obligation is recorded. The
        // merge step moves it onto the booking that stays; whatever order of this booking nothing settled was voided above, as for any cancellation.
        if (payload.ReasonCode == BookingCancellationReasons.MergeDuplicate)
        {
            _logger.LogInformation(
                "Booking {BookingId} cancelled as a duplicate of a client merge: the payment on order {OrderId} (tenant {TenantId}) is kept, no refund owed (#7486).",
                payload.BookingId.Value, order.Id.Value, tenantId.Value);
            return;
        }

        // DEC-274 item 2 (#7474) — the participant cancelled after the window: the payment is KEPT, so no
        // obligation is recorded. An order nothing ever settled was voided above, which is no refund either.
        if (payload.WithoutRefund)
        {
            _logger.LogInformation(
                "Booking {BookingId} cancelled after the window: the payment on order {OrderId} (tenant {TenantId}) is kept, no refund owed (DEC-274).",
                payload.BookingId.Value, order.Id.Value, tenantId.Value);
            return;
        }

        // DEC-405 (#10302) — the person who cancelled the class chose a one-class membership or a move for this
        // booking: the money is kept and turned into that, so nothing is owed back. Exactly one outcome closes a
        // payment; the membership itself is made by its own consumer of this same event.
        if (payload.ClassCancelOutcome is FlowOS.Modules.Booking.Domain.Entities.ClassCancelOutcome.OneClassMembership
            or FlowOS.Modules.Booking.Domain.Entities.ClassCancelOutcome.Move)
        {
            _logger.LogInformation(
                "Booking {BookingId} cancelled with outcome {Outcome}: the payment on order {OrderId} (tenant {TenantId}) is kept and turned into it, no refund owed (DEC-405).",
                payload.BookingId.Value, payload.ClassCancelOutcome, order.Id.Value, tenantId.Value);
            return;
        }

        // Only a Charge/Cash row moved actual money. A Comp or WriteOff row settles the order with no money
        // changing hands (ADR-0017); flagging it RefundOwed would tell the host to hand back money that
        // was never collected in the first place, assuming the full order price instead of what was
        // actually received (#3444).
        // #11684 — a charge already returned in full has nothing left to owe: marking it RefundOwed would show «Повернути» for a return of 0 ₴.
        // This also makes the handler safe under at-least-once delivery: a replay finds each row already
        // RefundOwed (or since moved on to Refunded/Failed by a later action) and the guard skips it.
        var owed = settlements
            .Where(p => (p.Status is PaymentStatus.Completed or PaymentStatus.Accepted || p.IsOwedInPart)
                     && p.Kind is SettlementKind.Charge or SettlementKind.Cash)
            .Where(p => !RefundLedger.IsFullyRefunded(p, settlements))
            .ToList();

        if (owed.Count == 0)
            return;

        // #5064 — COMMITTED PER ROW, not once for the whole loop, for the same reason
        // PaymentRefundOwedOnOrderVoidedHandler is: a concurrency conflict on one row must not roll back
        // every other row this cancellation legitimately marked RefundOwed. A lost race is reloaded and
        // judged by RefundOwedWriter (#10905), and only rows that really stand RefundOwed in the store
        // reach the automatic refund below (M10: the in-memory status of a row that lost its race lies).
        //
        // A row that loses its race twice does not stop the rest: the rows before it are already RefundOwed in the store and a redelivery no longer
        // selects them, so skipping their automatic refund here would leave it undone for good. The failure is rethrown AFTER the refunds, so the outbox
        // redelivers for the row that still needs recording.
        var recorded = new List<Payment>();
        InvalidOperationException? lostTwice = null;
        foreach (var payment in owed)
        {
            Payment? marked;
            try
            {
                marked = await RefundOwedWriter.MarkAsync(_payments, payment, RefundOwedReason.BookingCancelled, now, _logger, cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Payment.ConcurrentModification)
            {
                lostTwice ??= ex;
                continue;
            }

            if (marked is null)
                continue;

            recorded.Add(marked);
            _logger.LogInformation(
                "Booking {BookingId} cancelled: payment {PaymentId} (order {OrderId}, tenant {TenantId}) is RefundOwed.",
                payload.BookingId.Value, marked.Id, order.Id.Value, tenantId.Value);
        }

        // DEC-405 (#10302) / D50-S2 — a class the host or space cancelled returns the money by itself, through the
        // provider, as the payee asking for it. Only then: a person's own cancellation keeps its manual refund. A
        // refund the provider (or a cash row with no provider) cannot make stays RefundOwed — the host's
        // «Потребує дії» item then leads to the manual action — so a failure here is logged, never thrown: the
        // obligation is already recorded above, and a redelivery would find nothing left to mark.
        // #12188 / D52-X65 item 2 — the space cancelling ONE booking is the same «nobody on her side chose it», so it returns by itself too.
        if (payload.ReasonCode is BookingCancellationReasons.ClassCancelled or BookingCancellationReasons.CancelledBySpace)
        {
            foreach (var payment in recorded)
            {
                try
                {
                    await _settleRefund.HandleAsync(
                            new SettleRefundCommand(tenantId, order.Payee, payment.Id, null, RefundOwedReason.BookingCancelled),
                            cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex,
                        "Automatic refund of payment {PaymentId} after class cancellation was not made ({Reason}); it stays RefundOwed for the host.",
                        payment.Id, ex.Message);
                }
            }
        }

        if (lostTwice is not null)
            throw lostTwice;
    }

    // The event's own shape, as JSON. Value objects serialise as { "Value": "<guid>" }.
    private sealed record BookingCancelledPayload(
        GuidValue? TenantId,
        GuidValue BookingId,
        GuidValue ClientId,
        GuidValue SlotId,
        DateTimeOffset OccurredAtUtc,
        string ReasonCode,
        bool WithoutRefund = false,
        FlowOS.Modules.Booking.Domain.Entities.ClassCancelOutcome? ClassCancelOutcome = null);

    private sealed record GuidValue(Guid Value);
}
