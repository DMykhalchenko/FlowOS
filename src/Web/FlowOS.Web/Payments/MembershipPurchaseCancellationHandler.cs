// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Commands;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>
/// #3738 — the money for a membership purchase ran out of time or lapsed after a refusal with no
/// successful retry, so the purchase attempt is abandoned and the debt it opened is taken off the books.
/// Shared by every route that means the same thing (<c>PaymentExpired</c>, <c>PaymentAbandonmentLapsed</c>,
/// <c>OrderAbandonedWithoutAttempt</c>); the subclasses supply only the event type, the reason code, and —
/// since #6426 — whether a live sibling attempt or an already-settled order defers the cancellation. A
/// REFUSAL itself (<c>PaymentFailed</c>, <c>MonobankPaymentFailed</c>, <c>PosChargeFailed</c>) is
/// deliberately NOT one of these routes — see <see cref="MembershipPurchaseOnAbandonmentLapsedHandler"/>.
/// </summary>
/// <remarks>
/// <para>Web layer, for the reason every outbox consumer here is: Payments must not reference Memberships
/// and Memberships must not reference Payments, and this reaction needs both (#1904).</para>
///
/// <para><b>Cancelling the purchase is only half the job.</b> The other half is the Order — owner ruling on
/// #3642, recorded as the FOURTH recurrence of "cancelled thing, live Order" (#3674/#3684/#3671). A
/// cancelled purchase whose order stays live leaves a debt no live checkout can settle and no client owes,
/// and every money view keeps naming it.</para>
/// </remarks>
public abstract class MembershipPurchaseCancellationHandler : IOutboxEventHandler
{
    private readonly IMembershipPurchaseRepository _purchases;
    private readonly IOrderRepository _orders;
    private readonly IPaymentRepository _payments;
    private readonly ILogger _logger;

    /// <summary>The order and settlement reads, exposed so a subclass can re-check its OWN trigger's premise.</summary>
    protected IOrderRepository Orders => _orders;

    protected IPaymentRepository Payments => _payments;

    protected MembershipPurchaseCancellationHandler(
        IMembershipPurchaseRepository purchases,
        IOrderRepository orders,
        IPaymentRepository payments,
        ILogger logger)
    {
        _purchases = purchases;
        _orders = orders;
        _payments = payments;
        _logger = logger;
    }

    public abstract string EventType { get; }

    /// <summary>The reason recorded on both the purchase and the voided order, so the two agree.</summary>
    protected abstract string ReasonCode { get; }

    /// <summary>
    /// Reads the event's payload down to the two things this handler acts on: whose tenant it is, and
    /// which membership purchase — if any — it is about.
    /// </summary>
    /// <remarks>
    /// Virtual because #3988 added a cancellation trigger that is NOT a payment outcome: an order whose
    /// window ran out with no settlement row ever created against it names no <c>PaymentId</c> and carries
    /// its subject reference under its own field, because there is no provider-facing ref when there was
    /// no provider call. The two halves below — cancel the purchase, void the order — are identical for
    /// both and stay in one place; only the reading of the envelope differs.
    /// </remarks>
    protected virtual bool TryReadPurchase(string payload, out TenantId tenantId, out Guid purchaseId)
    {
        var outcome = JsonSerializer.Deserialize<PaymentOutcomePayload>(payload)
            ?? throw new InvalidOperationException("outbox.payment_outcome_unreadable");

        tenantId = new TenantId(outcome.TenantId.Value);

        // The event's OrderId carries the payment's provider-facing order ref, which for a membership
        // checkout IS the purchase's subject ref. Anything this convention did not produce — a booking
        // payment, a shop order — parses false: not ours, nothing to cancel. Every consumer sees every
        // payment, so "not mine" is the ordinary answer here, not an error.
        return MembershipPurchaseOrderId.TryParsePurchaseId(outcome.OrderId, out purchaseId);
    }

    /// <summary>
    /// Re-checks the TRIGGER's own premise against live state before anything is cancelled. Default: true —
    /// a payment outcome is a fact about a row that has already happened and cannot be undone by later state.
    /// </summary>
    /// <remarks>
    /// #3988 needs it because its trigger's premise is an ABSENCE ("this order has no payment row"), measured
    /// by a sweep's SELECT and not revalidated when the outbox row drains. An absence can stop being true
    /// between the two, and the window is not theoretical: the first tick after a deploy drains a backlog.
    /// </remarks>
    protected virtual Task<bool> StillAppliesAsync(TenantId tenantId, Guid purchaseId, CancellationToken cancellationToken)
        => Task.FromResult(true);

    /// <summary>
    /// #6426 — true only for the route that reacts to a LAPSE (a grace window running out), where a live
    /// sibling attempt or an already-settled order is the ordinary, expected race and must defer the
    /// cancellation rather than perform it. False (the default) for every other route: <c>PaymentExpired</c>
    /// and <c>OrderAbandonedWithoutAttempt</c> keep the #3821 behaviour of cancelling the purchase and
    /// recording any coincidentally-settled money as refund-owed — widening this to them is a separate,
    /// deliberate change, not a side effect of #6426 (flagged, not assumed, in the #6426 design pass).
    /// </summary>
    protected virtual bool GuardsAgainstLiveSiblingOrSettledOrder => false;

    /// <summary>
    /// #10937 H4 — the narrower half of the guard above: only a LIVE (Pending) sibling attempt defers the
    /// cancellation, a settled order does not. <c>PaymentExpired</c> needs exactly this and no more: a
    /// superseded Tap-to-Phone attempt is expired by <c>InitiatePosCharge</c> in the same SaveChanges that
    /// creates its replacement, so the event always drains with a Pending sibling on the order, and cancelling
    /// the purchase then strands the payer of the new link in RefundOwed. A settled order still falls through
    /// to the #3821 refund-owed path.
    /// </summary>
    protected virtual bool DefersToLivePendingSibling => false;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        if (!TryReadPurchase(message.Payload, out var tenantId, out var purchaseId))
            return;

        if (!await StillAppliesAsync(tenantId, purchaseId, cancellationToken).ConfigureAwait(false))
            return;

        var purchase = await _purchases
            .FindAsync(new MembershipPurchaseId(purchaseId), tenantId, cancellationToken)
            .ConfigureAwait(false);

        if (purchase is null)
            return;

        // A COMPLETED purchase is left exactly as it stands, and this guard is why the handler reads the
        // status instead of just calling Cancel: the aggregate THROWS on a completed purchase
        // (membership.purchase_already_completed), deliberately — the client already holds the membership,
        // so cancelling would strand the entitlement while the record claims it was never bought.
        //
        // But an outbox handler must not throw over an ordinary sequence of events. A late or duplicate
        // failure notice arriving after the payment completed is normal traffic under at-least-once
        // delivery, not a defect, and letting it throw would jam this row's retries forever while the
        // drainer re-delivered it. So the refusal is honoured here as a no-op, and the aggregate keeps its
        // throw for callers that genuinely got it wrong.
        if (purchase.Status == MembershipPurchaseStatus.Completed)
        {
            _logger.LogInformation(
                "Ignoring {EventType} for membership purchase {PurchaseId}: already completed.",
                EventType, purchaseId);
            return;
        }

        Order? preloadedOrder = null;
        IReadOnlyList<Payment>? preloadedAttempts = null;

        if (GuardsAgainstLiveSiblingOrSettledOrder || DefersToLivePendingSibling)
        {
            var (defer, order, attempts) = await EvaluateLiveSiblingOrSettledOrderAsync(tenantId, purchaseId, GuardsAgainstLiveSiblingOrSettledOrder, cancellationToken)
                .ConfigureAwait(false);

            if (defer)
                return;

            // Reused by VoidOrderAsync below, so the guarded route reads the order and its attempts once,
            // not twice — the read above already IS the read VoidOrderAsync would otherwise repeat for the
            // ordinary case (no pending sibling, order not settled) this guard exists to let through (#6426).
            preloadedOrder = order;
            preloadedAttempts = attempts;
        }

        // Idempotent on the aggregate: a second delivery finds it already Cancelled and returns without
        // raising a second event or overwriting the first reason.
        purchase.Cancel(ReasonCode, DateTimeOffset.UtcNow);
        await _purchases.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await VoidOrderAsync(tenantId, purchaseId, preloadedOrder, preloadedAttempts, cancellationToken).ConfigureAwait(false);

        _logger.LogInformation(
            "Membership purchase {PurchaseId} cancelled ({ReasonCode}) after {EventType}.",
            purchaseId, ReasonCode, EventType);
    }

    /// <summary>
    /// THIS EVENT IS ABOUT ONE ATTEMPT; THE PURCHASE ANSWERS TO THE ORDER (#6426, mirroring Booking's
    /// <c>SeatReleaseOnPaymentAbandonmentHandler</c>). A retry mints its own <c>Payment</c> row against the
    /// SAME order — <c>MembershipPurchaseOrderId</c>'s <c>:retry:&lt;hex&gt;</c> convention strips back to
    /// the one purchase id — so a trigger that fires after a retry has already settled the order, or while
    /// a retry is still in flight, must not cancel a purchase that is (or may yet be) paid. A live sibling's
    /// own eventual outcome brings this handler back here.
    /// </summary>
    /// <remarks>
    /// Returns the order and attempts it read, alongside the verdict, so <see cref="HandleAsync"/> can hand
    /// them to <see cref="VoidOrderAsync"/> instead of that method reading them a second time.
    /// </remarks>
    private async Task<(bool Defer, Order? Order, IReadOnlyList<Payment> Attempts)> EvaluateLiveSiblingOrSettledOrderAsync(
        TenantId tenantId, Guid purchaseId, bool deferWhenSettled, CancellationToken cancellationToken)
    {
        var subjectRef = MembershipPurchaseOrderId.For(purchaseId);
        var order = await _orders.FindBySubjectRefAsync(tenantId, subjectRef, cancellationToken).ConfigureAwait(false);

        if (order is null || order.CurrentSubjectRef != subjectRef)
            return (false, order, []);

        var attempts = await _payments.GetByOrderAsync(order.Id, tenantId, cancellationToken).ConfigureAwait(false);

        if (deferWhenSettled && order.IsSettled(attempts.Select(SettlementLine.From)))
        {
            _logger.LogInformation(
                "Ignoring {EventType} for membership purchase {PurchaseId}: its order is already settled.",
                EventType, purchaseId);
            return (true, order, attempts);
        }

        if (attempts.Any(p => p.Status is PaymentStatus.Pending))
        {
            _logger.LogInformation(
                "Ignoring {EventType} for membership purchase {PurchaseId}: another payment attempt on its order is still pending.",
                EventType, purchaseId);
            return (true, order, attempts);
        }

        return (false, order, attempts);
    }

    private async Task VoidOrderAsync(
        TenantId tenantId, Guid purchaseId, Order? preloadedOrder, IReadOnlyList<Payment>? preloadedAttempts,
        CancellationToken cancellationToken)
    {
        var subjectRef = MembershipPurchaseOrderId.For(purchaseId);
        var order = preloadedOrder ?? await _orders.FindBySubjectRefAsync(tenantId, subjectRef, cancellationToken).ConfigureAwait(false);

        // No order under this purchase: #3736's handler has not drained yet, or never ran. Nothing to void,
        // and nothing to repair — that handler is idempotent and will provision against a purchase that is
        // by then already Cancelled, which is a zero-risk tombstone rather than a live debt.
        if (order is null)
            return;

        // The subject list is APPEND-ONLY (#3443), so an order repointed at a different subject is still
        // found by the one it no longer covers. What the order stands for NOW is what decides.
        if (order.CurrentSubjectRef != subjectRef)
            return;

        var settlements = preloadedAttempts ?? await _payments.GetByOrderAsync(order.Id, tenantId, cancellationToken).ConfigureAwait(false);

        // Money already collected is owed BACK, not voided away — Order.Void refuses such an order with
        // payment.order_has_settlements, and mirroring the check here keeps that refusal from surfacing as
        // a thrown outbox handler. Reaching this state at all would be odd (a purchase whose payment both
        // completed and then failed), but "odd" is not "impossible", and the failure mode of guessing is a
        // jammed outbox row rather than a visible error.
        // #3821 — the settled rows are marked REFUND-OWED here, not merely left alone. This branch used to
        // log "left standing for the refund path" and return, which named a path that did not exist: no
        // consumer re-examines an order after this, so the money sat captured with no obligation recorded
        // anywhere. The booking twin (PaymentRefundOwedOnBookingCancellationHandler) has always done this;
        // the membership side simply had not.
        //
        // It is the interleaving #3821's own handler CANNOT reach, and the two are complements rather than
        // duplicates: that one keys on the order being voided, and this is precisely the case where the
        // void is REFUSED because money is on it. Reached when the late callback commits before
        // PaymentExpired drains — a five-second window, and a routine one.
        var owed = settlements
            .Where(p => p.Status is PaymentStatus.Completed or PaymentStatus.Accepted
                     && p.Kind is SettlementKind.Charge or SettlementKind.Cash)
            .Where(p => !RefundLedger.IsFullyRefunded(p, settlements))
            .ToList();

        if (owed.Count > 0)
        {
            // Only a Charge/Cash row moved actual money; a Comp or WriteOff settles the order with nothing
            // changing hands, so owing it back would invent a debt to the client (ADR-0017, #3444).
            // Idempotent under at-least-once delivery: a replay finds each row already RefundOwed and
            // MarkRefundOwed's own guard skips it.
            //
            // #5064 — COMMITTED PER ROW, not once for the whole loop: Payment now carries an xmin
            // concurrency token, and a conflict on one row must not roll back every other row this
            // cancellation legitimately marked RefundOwed. A lost race is logged and skipped — idempotent
            // outbox redelivery is this handler's own retry mechanism.
            var now = DateTimeOffset.UtcNow;
            foreach (var payment in owed)
            {
                await RefundOwedWriter.MarkAsync(_payments, payment, RefundOwedReason.SettledAfterOrderVoided, now, _logger, cancellationToken).ConfigureAwait(false);
            }

            _logger.LogWarning(
                "Membership purchase {PurchaseId} was cancelled but its order {OrderId} carries settled payment(s) — recorded as refund-owed; the order is left standing rather than voided.",
                purchaseId, order.Id.Value);
            return;
        }

        // Settled by rows that moved no money (a comp, a write-off). Nothing to owe back, and Order.Void
        // would still refuse the order, so there is nothing to do but say so.
        if (settlements.Any(p => p.Status is PaymentStatus.Completed or PaymentStatus.Accepted))
        {
            _logger.LogInformation(
                "Membership purchase {PurchaseId} was cancelled; its order {OrderId} is settled by non-money rows only — nothing owed back, order left standing.",
                purchaseId, order.Id.Value);
            return;
        }

        // Idempotent: Void returns early when the order is already voided, so a replay raises no second
        // OrderVoided and does not overwrite the first reason.
        order.Void(settlements.Select(SettlementLine.From), ReasonCode, DateTimeOffset.UtcNow);
        await _orders.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    // PaymentFailed carries an extra FailureCode; System.Text.Json ignores members the target does not
    // declare, so one payload type reads both events. The fields both share are the ones this needs.
    private sealed record PaymentOutcomePayload(
        GuidValue TenantId, GuidValue PaymentId, string OrderId, DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}
