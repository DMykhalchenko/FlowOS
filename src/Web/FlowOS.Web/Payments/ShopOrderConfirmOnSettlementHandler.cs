// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Shop.Application.Commands;
using FlowOS.Modules.Shop.Domain.ValueObjects;
using ShopOrderId = FlowOS.Modules.Shop.Domain.ValueObjects.OrderId;

namespace FlowOS.Web.Payments;

/// <summary>#9392 — a shop order waiting for payment is confirmed once nothing is left owing on its Payments order, however the money landed.</summary>
public abstract class ShopOrderConfirmOnSettlementHandler : IOutboxEventHandler
{
    private readonly OrderProvisioner _provisioner;
    private readonly IPaymentRepository _payments;
    private readonly ConfirmOrderHandler _confirm;

    protected ShopOrderConfirmOnSettlementHandler(OrderProvisioner provisioner, IPaymentRepository payments, ConfirmOrderHandler confirm)
    {
        _provisioner = provisioner; _payments = payments; _confirm = confirm;
    }

    public abstract string EventType { get; }

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<SettlementPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.payment_settlement_unreadable");

        if (!ShopOrderPaymentOrderId.TryParseOrderId(payload.OrderId, out var shopOrderId))
            return;

        var tenantId = new TenantId(payload.TenantId.Value);
        var order = await _provisioner.FindAsync(tenantId, ShopOrderPaymentOrderId.For(shopOrderId), cancellationToken).ConfigureAwait(false);
        if (order is null)
            return;

        // A part payment leaves the order waiting.
        var settlements = await _payments.GetByOrderAsync(order.Id, tenantId, cancellationToken).ConfigureAwait(false);
        if (order.OutstandingKopecks(settlements.Select(SettlementLine.From)) > 0)
            return;

        await _confirm.HandleAsync(new ConfirmOrderCommand(tenantId, new ShopOrderId(shopOrderId)), cancellationToken).ConfigureAwait(false);
    }

    private sealed record SettlementPayload(GuidValue TenantId, string OrderId);

    private sealed record GuidValue(Guid Value);
}
