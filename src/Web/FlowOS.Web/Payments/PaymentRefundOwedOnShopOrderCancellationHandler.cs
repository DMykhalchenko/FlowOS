// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

// #6088 / #5950 — the shop-order twin of PaymentRefundOwedOnBookingCancellationHandler: cancelling a
// shop order that already collected money must not leave that money silently kept, with nothing
// recording it is owed back. Shop.Order.Cancel() stays unmodified and ungated by this — cancellation is
// always allowed regardless of Payments-side settlement state, matching the module boundary (Shop must
// never query Payments before acting) and the same asymmetry Booking already lives with.
//
// ShopOrderPaymentOrderId.For(orderId) is the only link between the two aggregates — no FK, by design.
public sealed class PaymentRefundOwedOnShopOrderCancellationHandler : IOutboxEventHandler
{
    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly ILogger<PaymentRefundOwedOnShopOrderCancellationHandler> _logger;

    public PaymentRefundOwedOnShopOrderCancellationHandler(
        IPaymentRepository payments, IOrderRepository orders, ILogger<PaymentRefundOwedOnShopOrderCancellationHandler> logger)
    {
        _payments = payments;
        _orders = orders;
        _logger = logger;
    }

    public string EventType => typeof(FlowOS.Modules.Shop.Domain.Events.OrderCancelled).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<OrderCancelledPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.shop_order_cancelled_unreadable");

        var tenantId = new TenantId(payload.TenantId.Value);
        var subjectRef = ShopOrderPaymentOrderId.For(payload.OrderId.Value);

        var order = await _orders.FindBySubjectRefAsync(tenantId, subjectRef, cancellationToken).ConfigureAwait(false);

        // No order was ever provisioned for this shop order — either the placement handler hasn't drained
        // yet (impossible for THIS event to have committed first, since Cancel requires an already-placed
        // order — see OrderPlacedProvisionsPaymentsOrderHandler's own remark) or it exhausted retries and
        // was poisoned. Either way, nothing to owe back.
        if (order is null)
            return;

        // Shop orders carry no repoint concept (unlike a rescheduled booking), so CurrentSubjectRef always
        // equals the subject ref this order was created under — kept as a guard for parity with the
        // booking handler and for idempotency, not because a shop order is expected to diverge.
        if (order.CurrentSubjectRef != subjectRef)
            return;

        var settlements = await _payments.GetByOrderAsync(order.Id, tenantId, cancellationToken).ConfigureAwait(false);
        var now = DateTimeOffset.UtcNow;

        // Nothing has ever settled this order — cancelling removes the obligation entirely. Void is
        // idempotent, so a replay is safe.
        var everSettled = settlements.Any(p => p.Status is PaymentStatus.Completed or PaymentStatus.Accepted);
        if (!everSettled)
        {
            order.Void(settlements.Select(SettlementLine.From), "shop.order_cancelled", now);
            await _orders.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        // Only a Charge/Cash row moved actual money — a Comp or WriteOff row settles with no money
        // changing hands, and flagging it RefundOwed would tell the host to hand back money never
        // collected. This also makes the handler safe under at-least-once delivery: a replay finds each
        // row already RefundOwed (or moved on) and the guard skips it.
        var owed = settlements
            .Where(p => p.Status is PaymentStatus.Completed or PaymentStatus.Accepted
                     && p.Kind is SettlementKind.Charge or SettlementKind.Cash)
            .ToList();

        if (owed.Count == 0)
            return;

        // Committed per row, not once for the whole loop — a concurrency conflict on one row must not
        // roll back every other row this cancellation legitimately marked RefundOwed.
        foreach (var payment in owed)
        {
            payment.MarkRefundOwed(RefundOwedReason.ShopOrderCancelled, now);

            if (!await _payments.TrySaveConcurrentlyAsync(payment, cancellationToken).ConfigureAwait(false))
                _logger.LogInformation(
                    "Payment {PaymentId} was settled by another writer while marking it RefundOwed after shop order {OrderId} cancelled; left as that writer settled it.",
                    payment.Id, payload.OrderId.Value);
        }
    }

    private sealed record OrderCancelledPayload(
        GuidValue TenantId,
        GuidValue OrderId,
        DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}
