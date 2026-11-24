// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Web.Notifications;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

// #5625 — the third of three reminders in epic #5591: an online checkout was started and never completed,
// so the booking stands unpaid while the seat is held. Owner ruling (2026-09-14): the client is reminded
// 1h after the checkout was abandoned, then once more 12h before the class starts — then silence; the seat
// is NOT released automatically by this task (a separate, deliberately out-of-scope product decision).
// Composed in Web because it spans Payments (the attempt), Booking (the seat), Scheduling (the class start
// time) and Notifications (dispatch), and no module may reference another (#1904) — same shape as
// UnclosedOccurrenceReminderSweeper (#5624), this epic's sibling.
//
// BOUNDED AND IDEMPOTENT WITHOUT A SECOND SOURCE OF TRUTH (AC): "due" is derived every tick straight from
// the Payment row's own CreatedAt and the booking's slot StartUtc — no reminder state is stored anywhere.
// Repeat sends within a stage are refused by Notifications' own correlation-key dedup (RequestNotification
// Command's unique index on tenant/recipient/correlation/channel/template), keyed on the PAYMENT's id, never
// by a flag this sweep would have to own and could drift from the row.
public sealed class PaymentReminderSweeper
{
    public const string AbandonedTemplateKey = "payment.client_checkout_abandoned";
    public const string FinalTemplateKey = "payment.client_checkout_abandoned_final";

    // Owner ruling (2026-09-14) — the first reminder's own delay.
    internal static readonly TimeSpan AbandonedDelay = TimeSpan.FromHours(1);

    // Owner ruling (2026-09-14) — the repeat's anchor: not a second delay off creation, but a lead time
    // before the CLASS STARTS. "Больше не шлём" after this — there is no third stage.
    internal static readonly TimeSpan FinalReminderLeadTime = TimeSpan.FromHours(12);

    // Batch size mirrors ExpireStalePaymentsCommand's own default (#3417) — the same shape of cross-tenant
    // sweep over the same Pending rows, just a different predicate over them.
    private const int BatchSize = 200;

    // #5808 — the floor GetReminderCandidatesAsync bounds its Expired-Monobank half against. See that
    // method's own comment for why a floor is needed at all; this is deliberately generous rather than
    // derived from a real booking-horizon constant, because none exists.
    private static readonly TimeSpan ExpiredCandidateWindow = TimeSpan.FromDays(30);

    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly IBookingRepository _bookings;
    private readonly GetSlotsByIdsQueryHandler _slots;
    private readonly ReconcileMonobankInvoicesHandler _reconcile;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly HostPushRequester _push;
    private readonly PayerPushActorResolver _payers;
    private readonly ILogger<PaymentReminderSweeper> _logger;

    public PaymentReminderSweeper(
        IPaymentRepository payments,
        IOrderRepository orders,
        IBookingRepository bookings,
        GetSlotsByIdsQueryHandler slots,
        ReconcileMonobankInvoicesHandler reconcile,
        RequestNotificationHandler requestNotification,
        HostPushRequester push,
        PayerPushActorResolver payers,
        ILogger<PaymentReminderSweeper> logger)
    {
        _payments = payments;
        _orders = orders;
        _bookings = bookings;
        _slots = slots;
        _reconcile = reconcile;
        _requestNotification = requestNotification;
        _push = push;
        _payers = payers;
        _logger = logger;
    }

    public async Task<int> SweepAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        // #5808 — GetReminderCandidatesAsync, not GetStalePendingAsync: a Monobank row that
        // MonobankInvoiceReconciliationWorker has already settled Expired locally must stay a candidate,
        // or the sweep can never see it again (see that method's own comment). `now` is not a real cutoff
        // here — the actual timing decisions are made per-row below, against CreatedAt/ExpiredAt and the
        // booking's slot — but the method still needs SOME upper bound, and "everything due as of now" is
        // exactly the candidate set this sweep must consider.
        var candidates = await _payments
            .GetReminderCandidatesAsync(now, now - ExpiredCandidateWindow, BatchSize, cancellationToken)
            .ConfigureAwait(false);

        var sent = 0;

        foreach (var payment in candidates)
        {
            // GetReminderCandidatesAsync carries every Pending row and Monobank-Expired row, refund
            // attempts included; only an online CHARGE has a checkout to resume. A POS/terminal charge is
            // in-person — the client is already standing at the desk, so "your online payment never
            // completed" does not apply to it.
            if (payment.Kind != SettlementKind.Charge || payment.Provider is not (PaymentProvider.Monobank or PaymentProvider.LiqPay))
                continue;

            // Not every Charge subject is a booking (a membership purchase uses its own subject-ref
            // convention) — this task's DoD is specifically "an unpaid booking".
            if (!BookingPaymentOrderId.TryParseBookingId(payment.ProviderOrderRef, out var bookingId))
                continue;

            try
            {
                sent += await RemindOneAsync(payment, bookingId, now, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One row's failure must not abort the sweep for the rest — same reasoning as every other
                // sweep here (PaymentExpiryWorker, UnclosedOccurrenceReminderSweeper).
                _logger.LogWarning(ex, "Failed to send a checkout-abandoned reminder for payment {PaymentId}", payment.Id);
            }
        }

        return sent;
    }

    private async Task<int> RemindOneAsync(Payment payment, Guid bookingId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var tenantId = payment.TenantId;

        var booking = await _bookings.FindAsync(new BookingId(bookingId), tenantId, cancellationToken).ConfigureAwait(false);
        // Cancelled, or never confirmed — nothing held for this attempt any more.
        if (booking is null || booking.Status != BookingStatus.Confirmed)
            return 0;

        var slots = await _slots
            .HandleAsync(new GetSlotsByIdsQuery(tenantId, [booking.SlotId.Value]), cancellationToken)
            .ConfigureAwait(false);
        var slot = slots.FirstOrDefault();
        // The class already started (or was deleted) — there is nothing left to complete the payment FOR.
        if (slot is null || slot.StartUtc <= now)
            return 0;

        // #5809 — the final reminder is a REPEAT of the abandoned one, not an independent trigger: it must
        // never fire before the checkout is itself abandoned, even for a class starting within the lead
        // time (where the lead-time condition alone is already true from the moment checkout starts).
        var abandonedDue = payment.CreatedAt <= now - AbandonedDelay;
        if (!abandonedDue)
            return 0;

        var finalDue = slot.StartUtc - FinalReminderLeadTime <= now;

        // Re-check the LIVE row right before sending, never the batch snapshot from SweepAsync — a webhook,
        // another tick, or the payer themselves may have settled it since GetReminderCandidatesAsync ran.
        // Pending OR Expired, same reasoning as the reconciled check below (#5723/#5808): the candidate
        // may already BE the locally-Expired row this sweep exists to still catch, and rejecting it here
        // before ever calling ReconcileAndReloadAsync would silently undo that fix.
        var fresh = await _payments.FindAsync(payment.Id, tenantId, cancellationToken).ConfigureAwait(false);
        if (fresh is not { Status: PaymentStatus.Pending or PaymentStatus.Expired })
            return 0;

        // Hard acceptance criterion (owner ruling 2026-09-14) — MonobankInvoiceReconciliationWorker settles
        // a row late, on its own 15-minute tick, only once it is >70 minutes old (Grace); this reminder can
        // fire as early as 60 minutes, before that sweep has necessarily asked. Force the SAME live check
        // right here instead of trusting the cached Pending read. ReconcileAndReloadAsync is a safe no-op —
        // it just returns the local row unchanged — for anything that is not a live Monobank attempt
        // (LiqPay has no provider status endpoint to ask; #3417's own PaymentExpiryWorker comment notes
        // this), so calling it unconditionally costs nothing extra for those rows.
        //
        // #5723 — Pending OR Expired, never just Pending. A Monobank invoice is 3600s (60 min) and
        // AbandonedDelay is 60 min, so by the time this line runs the live query almost always comes back
        // Expired, not Pending — that IS "abandoned", per MonobankInvoiceStatus's own doc comment ("the
        // invoice's window closed with nobody paying"), not a reason to suppress the reminder about it.
        // Only a genuinely different provider answer (Completed, Failed, …) means the client is done with
        // this attempt one way or the other and should hear nothing further.
        var subjectRef = BookingPaymentOrderId.For(bookingId);
        var reconciled = await _reconcile.ReconcileAndReloadAsync(tenantId, subjectRef, cancellationToken).ConfigureAwait(false);
        if (reconciled is not { Status: PaymentStatus.Pending or PaymentStatus.Expired })
            return 0;

        // The order may already be settled by something OTHER than this attempt (cash at the desk, a
        // comp) while this row itself is still nominally Pending — SeatReleaseOnPaymentAbandonmentHandler
        // reads the same signal for the same reason: the seat, and here the reminder, answers to the
        // ORDER, not to one attempt against it.
        var order = await _orders.FindAsync(fresh.OrderId, tenantId, cancellationToken).ConfigureAwait(false);
        if (order is not null)
        {
            var settlements = await _payments.GetByOrderAsync(order.Id, tenantId, cancellationToken).ConfigureAwait(false);
            if (order.IsSettled(settlements.Select(SettlementLine.From)))
                return 0;
        }

        var recipient = PaymentPayerRecipient.Of(fresh.ClientId);
        if (recipient is null)
        {
            _logger.LogWarning("Payment {PaymentId} has no resolvable recipient for its checkout reminder.", payment.Id);
            return 0;
        }

        var parameters = new Dictionary<string, string>
        {
            [NotificationParameterKeys.TargetRoute] = $"/me/event/{slot.Id}",
            ["Price"] = PublicPriceDisplay.Format(fresh.AmountKopecks),
        };

        var templateKey = finalDue ? FinalTemplateKey : AbandonedTemplateKey;

        try
        {
            await _requestNotification.HandleAsync(
                new RequestNotificationCommand(
                    tenantId, NotificationChannel.Email, templateKey, recipient,
                    payment.Id.Value.ToString(), parameters),
                cancellationToken).ConfigureAwait(false);

            if (finalDue)
                await PushFinalAsync(fresh, tenantId, templateKey, payment, parameters, cancellationToken).ConfigureAwait(false);
            return 1;
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
        {
            // Already reminded for this payment at this stage — the correct outcome of an at-least-15-
            // minute re-sweep while the checkout stays abandoned, not an error.
            return 0;
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            _logger.LogWarning(
                ex, "{TemplateKey} reminder refused for payment {PaymentId}.", templateKey, payment.Id);
            return 0;
        }
    }

    // D52-X25 — only the LAST abandonment pushes; the first stays in the app and by e-mail. Best-effort and in its own try: a push that fails must not be retried into the
    // e-mail row that already exists (a re-sweep meets DuplicateRequest there and would never reach the push again).
    private async Task PushFinalAsync(
        Payment fresh, FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, string templateKey, Payment payment, IReadOnlyDictionary<string, string> parameters, CancellationToken cancellationToken)
    {
        try
        {
            if (await _payers.ResolveAsync(fresh.ClientId, tenantId, cancellationToken).ConfigureAwait(false) is { } payer)
                await _push.RequestAsync(
                    tenantId, templateKey, EventRelation.Attends, payer, payment.Id.Value.ToString(), parameters, isRequeue: false, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "The final checkout reminder push failed for payment {PaymentId}.", payment.Id.Value);
        }
    }
}
