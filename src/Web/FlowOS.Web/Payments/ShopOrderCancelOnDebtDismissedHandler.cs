// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Shop.Application.Commands;
using FlowOS.Modules.Shop.Domain.Aggregates;
using IPaymentOrderRepository = FlowOS.Modules.Payments.Application.Queries.IOrderRepository;
using IShopOrderRepository = FlowOS.Modules.Shop.Application.Queries.IOrderRepository;
using PaymentOrderId = FlowOS.Modules.Payments.Domain.ValueObjects.OrderId;
using ShopOrderId = FlowOS.Modules.Shop.Domain.ValueObjects.OrderId;

namespace FlowOS.Web.Payments;

/// <summary>#9392 — the host dismissed the debt of a shop order that still waits for payment: there is nothing left to wait for, so the order is cancelled
/// and its stock goes back. An order already confirmed or handed over keeps its goods; only the debt is gone.</summary>
internal sealed class ShopOrderCancelOnDebtDismissedHandler(IPaymentOrderRepository paymentOrders, IShopOrderRepository shopOrders, CancelOrderHandler cancel)
    : IOutboxEventHandler
{
    public string EventType => typeof(OrderVoided).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<VoidedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.order_voided_unreadable");

        if (payload.Reason != DismissUnpaidOrderHandler.ReasonCode)
            return;

        var tenantId = new TenantId(payload.TenantId.Value);
        var debt = await paymentOrders.FindAsync(new PaymentOrderId(payload.OrderId.Value), tenantId, cancellationToken).ConfigureAwait(false);
        if (debt is null || !ShopOrderPaymentOrderId.TryParseOrderId(debt.CurrentSubjectRef, out var shopOrderId))
            return;

        var order = await shopOrders.FindAsync(new ShopOrderId(shopOrderId), tenantId, cancellationToken).ConfigureAwait(false);
        if (order is not { Status: OrderStatus.Pending })
            return;

        await cancel.HandleAsync(new CancelOrderCommand(tenantId, order.Id), cancellationToken).ConfigureAwait(false);
    }

    private sealed record VoidedPayload(GuidValue TenantId, GuidValue OrderId, string Reason);

    private sealed record GuidValue(Guid Value);
}
