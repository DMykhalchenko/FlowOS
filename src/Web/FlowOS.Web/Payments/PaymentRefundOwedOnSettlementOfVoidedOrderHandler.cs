// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>
/// #3821 — money that lands AFTER its order was voided is owed back, and until now nothing said so.
///
/// <para><b>The exact mirror of <see cref="PaymentRefundOwedOnOrderVoidedHandler"/> (#3699), and the half
/// it cannot cover.</b> That handler fires on <c>OrderVoided</c> and sweeps the settlements that already
/// exist — it answers "this order was voided; what money is already on it?". It runs once, at void time,
/// and a settlement arriving one second later is invisible to it forever, because nothing re-reads a
/// voided order afterwards. This handler asks the reverse question at the reverse moment: "money landed;
/// is the order it was for still standing?"</para>
///
/// <para><b>The window is real, not theoretical.</b> <see cref="Payment.IsSettleable"/> admits
/// <c>Expired</c>, deliberately — a provider callback that arrives after our own TTL still describes money
/// that genuinely moved, and refusing it would lose the record of a real charge. So the ordinary sequence
/// is: the payment ages out, <c>PaymentExpiryWorker</c> expires it, a consumer voids the order it funded
/// (#3738 does exactly this for a membership purchase), and THEN the late callback completes the payment.
/// Before this handler the end state was money captured, nothing granted, no refund record, and no alert
/// — only a log line in whichever consumer noticed.</para>
/// </summary>
/// <remarks>
/// <para>Registered for every settlement event rather than for <c>PaymentCompleted</c> alone, because the
/// window belongs to the ORDER's state and not to how the money was collected: a cash row recorded against
/// a voided order strands a client exactly as thoroughly as a late card callback. The subclasses supply
/// only the event type — the four events share the <c>(TenantId, PaymentId, OrderId, …, OccurredAt)</c>
/// prefix this reads, and System.Text.Json ignores the members each one adds on top.</para>
///
/// <para>Note this is a DIFFERENT reaction to those same events than #3820's (which grants the membership
/// a settlement paid for). Both are needed and neither subsumes the other: one is what the client gets
/// when the order stands, the other is what they are owed when it does not.</para>
/// </remarks>
// #3824 — this handler used to write its own third spelling of the same outcome
// PaymentRefundOwedOnOrderVoidedHandler and ProcessLiqPayCallbackCommand also record. All three (and
// MembershipPurchaseCancellationHandler's fourth) now write the shared RefundOwedReason.SettledAfterOrderVoided.
public abstract class PaymentRefundOwedOnSettlementOfVoidedOrderHandler : IOutboxEventHandler
{
    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly ILogger _logger;

    protected PaymentRefundOwedOnSettlementOfVoidedOrderHandler(
        IPaymentRepository payments,
        IOrderRepository orders,
        ILogger logger)
    {
        _payments = payments;
        _orders = orders;
        _logger = logger;
    }

    public abstract string EventType { get; }

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<SettlementPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.settlement_unreadable");

        var tenantId = new TenantId(payload.TenantId.Value);

        var payment = await _payments
            .FindAsync(new PaymentId(payload.PaymentId.Value), tenantId, cancellationToken)
            .ConfigureAwait(false);

        if (payment is null)
            return;

        // Only a row that MOVED MONEY can be owed back — same rule as the #3699 twin, and the reason it is
        // repeated rather than inferred: a Comp or WriteOff settles the order with nothing changing hands,
        // so "refunding" it would invent an obligation to pay someone money they never sent.
        if (payment.Kind is not (SettlementKind.Charge or SettlementKind.Cash))
            return;

        // Re-read the payment's CURRENT status rather than trusting the event. Under at-least-once delivery
        // a replay can arrive after the row has already moved on — MarkRefundOwed returns early on a row
        // that is already RefundOwed, but THROWS on any other non-settled status, and a throwing outbox
        // handler jams its row's retries forever instead of reporting anything.
        if (payment.Status is not (PaymentStatus.Completed or PaymentStatus.Accepted))
            return;

        var order = await _orders.FindAsync(payment.OrderId, tenantId, cancellationToken).ConfigureAwait(false);

        // No order, or an order still standing — the overwhelmingly common case, and the whole point of the
        // handler is that it costs one read to answer. A live order's settlement is simply the money
        // arriving for something the client is still getting.
        if (order is null || !order.IsVoided)
            return;

        // Stamped with the SETTLEMENT's own instant, not the drain's. Under a backlog those differ
        // arbitrarily, and RefundOwedAt is what the money views read — an obligation dated by when the
        // outbox got round to it is not dated at all. Same reasoning as #3737's validity window.
        payment.MarkRefundOwed(RefundOwedReason.SettledAfterOrderVoided, payload.OccurredAt);

        // #5064 — Payment now carries an xmin concurrency token; a lost race here is logged and skipped
        // rather than reloaded inline — idempotent outbox redelivery (at-least-once) is this handler's own
        // retry mechanism.
        if (!await _payments.TrySaveConcurrentlyAsync(payment, cancellationToken).ConfigureAwait(false))
        {
            _logger.LogInformation(
                "Payment {PaymentId} was settled by another writer while marking it RefundOwed after order {OrderId} voided; left as that writer settled it.",
                payment.Id.Value, order.Id.Value);
            return;
        }

        _logger.LogWarning(
            "Payment {PaymentId} settled against order {OrderId}, which was already voided — recorded as refund-owed after {EventType}.",
            payment.Id.Value, order.Id.Value, EventType);
    }

    // The four settlement events share this prefix; each adds members of its own (a Method, an InvoiceId)
    // that System.Text.Json ignores here. Value objects serialise as { "Value": "<guid>" }.
    private sealed record SettlementPayload(GuidValue TenantId, GuidValue PaymentId, string OrderId, DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}
