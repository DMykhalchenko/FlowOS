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
/// #3738 — the money for a membership purchase failed or ran out of time, so the purchase attempt is
/// abandoned and the debt it opened is taken off the books. Shared by the two events that mean the same
/// thing (<c>PaymentFailed</c>, <c>PaymentExpired</c>); the subclasses supply only the event type and the
/// reason code, because a copy each is two chances for them to drift apart on the order half.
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

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<PaymentOutcomePayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.payment_outcome_unreadable");

        // The event's OrderId carries the payment's provider-facing order ref, which for a membership
        // checkout IS the purchase's subject ref. Anything this convention did not produce — a booking
        // payment, a shop order — parses false: not ours, nothing to cancel. Every consumer sees every
        // payment, so "not mine" is the ordinary answer here, not an error.
        if (!MembershipPurchaseOrderId.TryParsePurchaseId(payload.OrderId, out var purchaseId))
            return;

        var tenantId = new TenantId(payload.TenantId.Value);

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

        // Idempotent on the aggregate: a second delivery finds it already Cancelled and returns without
        // raising a second event or overwriting the first reason.
        purchase.Cancel(ReasonCode, DateTimeOffset.UtcNow);
        await _purchases.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await VoidOrderAsync(tenantId, purchaseId, cancellationToken).ConfigureAwait(false);

        _logger.LogInformation(
            "Membership purchase {PurchaseId} cancelled ({ReasonCode}) after {EventType}.",
            purchaseId, ReasonCode, EventType);
    }

    private async Task VoidOrderAsync(TenantId tenantId, Guid purchaseId, CancellationToken cancellationToken)
    {
        var subjectRef = MembershipPurchaseOrderId.For(purchaseId);
        var order = await _orders.FindBySubjectRefAsync(tenantId, subjectRef, cancellationToken).ConfigureAwait(false);

        // No order under this purchase: #3736's handler has not drained yet, or never ran. Nothing to void,
        // and nothing to repair — that handler is idempotent and will provision against a purchase that is
        // by then already Cancelled, which is a zero-risk tombstone rather than a live debt.
        if (order is null)
            return;

        // The subject list is APPEND-ONLY (#3443), so an order repointed at a different subject is still
        // found by the one it no longer covers. What the order stands for NOW is what decides.
        if (order.CurrentSubjectRef != subjectRef)
            return;

        var settlements = await _payments.GetByOrderAsync(order.Id, tenantId, cancellationToken).ConfigureAwait(false);

        // Money already collected is owed BACK, not voided away — Order.Void refuses such an order with
        // payment.order_has_settlements, and mirroring the check here keeps that refusal from surfacing as
        // a thrown outbox handler. Reaching this state at all would be odd (a purchase whose payment both
        // completed and then failed), but "odd" is not "impossible", and the failure mode of guessing is a
        // jammed outbox row rather than a visible error.
        var everSettled = settlements.Any(p => p.Status is PaymentStatus.Completed or PaymentStatus.Accepted);
        if (everSettled)
        {
            _logger.LogWarning(
                "Membership purchase {PurchaseId} was cancelled but its order {OrderId} carries a settled payment — left standing for the refund path, not voided.",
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
