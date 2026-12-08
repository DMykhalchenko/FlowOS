// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging;
using PaymentsOrderRepository = FlowOS.Modules.Payments.Application.Queries.IOrderRepository;
using PaymentRepository = FlowOS.Modules.Payments.Application.Queries.IPaymentRepository;
using ShopOrderStatus = FlowOS.Modules.Shop.Domain.Aggregates.OrderStatus;
using ShopOrderId = FlowOS.Modules.Shop.Domain.ValueObjects.OrderId;
using ShopOrderRepository = FlowOS.Modules.Shop.Application.Queries.IOrderRepository;

namespace FlowOS.Web.Payments;

/// <summary>
/// #6088 / #5950 (owner ruling, 2026-09-20/23) — a shop order gets a real settlement story the moment
/// it is placed, the same way a confirmed booking's does (<see cref="OrderOnBookingConfirmedHandler"/>,
/// #3478/ADR-0017). Until this handler, no shop order ever provisioned a Payments order at all, so a
/// studio selling a mat had no way to see which orders were settled.
/// </summary>
/// <remarks>
/// Lives in the Web layer because Web is the composition root: Shop and Payments must stay unaware of
/// one another, and this handler needs both — Shop's order (for the line items a description names) and
/// Payments' provisioning (#1904).
/// </remarks>
public sealed class OrderPlacedProvisionsPaymentsOrderHandler : IOutboxEventHandler
{
    private readonly PaymentsOrderRepository _paymentsOrders;
    private readonly OrderProvisioner _provisioner;
    private readonly ShopOrderRepository _shopOrders;
    private readonly IPaymentPayerResolver _payerResolver;
    private readonly PaymentRepository _payments;
    private readonly TimeProvider _clock;
    private readonly ILogger<OrderPlacedProvisionsPaymentsOrderHandler> _logger;

    public OrderPlacedProvisionsPaymentsOrderHandler(
        PaymentsOrderRepository paymentsOrders,
        OrderProvisioner provisioner,
        ShopOrderRepository shopOrders,
        IPaymentPayerResolver payerResolver,
        PaymentRepository payments,
        TimeProvider clock,
        ILogger<OrderPlacedProvisionsPaymentsOrderHandler> logger)
    {
        _paymentsOrders = paymentsOrders;
        _provisioner = provisioner;
        _shopOrders = shopOrders;
        _payerResolver = payerResolver;
        _payments = payments;
        _clock = clock;
        _logger = logger;
    }

    public string EventType => typeof(FlowOS.Modules.Shop.Domain.Events.OrderPlaced).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<OrderPlacedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.shop_order_placed_unreadable");

        var tenantId = new TenantId(payload.TenantId.Value);

        // Shop has no hoteling/practitioner-ownership concept — a shop sale is the studio's own
        // catalogue, never an individual practitioner's event. Unlike a booking's slot-derived payee,
        // there is nothing else to read here.
        var payee = ConnectionOwner.Studio(tenantId);

        var payer = await _payerResolver
            .ResolveFromCrmClientAsync(tenantId, payload.ClientId.Value, cancellationToken)
            .ConfigureAwait(false);

        // The description is built from the order's OWN line items rather than carried on the event, so
        // OrderPlaced stays minimal — the same choice OrderOnBookingConfirmedHandler makes by reading the
        // slot's title fresh rather than trusting a copy. A shop order is immutable after Place() (no
        // reprice path exists), so there is no restatement race to guard against here.
        var shopOrder = await _shopOrders
            .FindAsync(new ShopOrderId(payload.OrderId.Value), tenantId, cancellationToken)
            .ConfigureAwait(false);
        var description = Describe(shopOrder);

        // Idempotent under at-least-once delivery: EnsureAsync keys on the subject reference and returns
        // the existing order untouched, so a replay writes nothing rather than a second debt.
        // #9172 — EnsureAsync takes the subject lock and the save commits it; a drain batch shares this scope, so release it on failure.
        var subjectRef = ShopOrderPaymentOrderId.For(payload.OrderId.Value);
        try
        {
            var order = await _provisioner.EnsureAsync(
                tenantId,
                payee,
                payer,
                subjectRef,
                payload.TotalKopecks,
                description,
                cancellationToken).ConfigureAwait(false);

            // #12371 — the cancellation may already have been handled, finding no order.
            if (shopOrder is { Status: ShopOrderStatus.Cancelled })
                await DebtOfCancelledSubject.VoidIfNothingSettledAsync(order, subjectRef, _payments, "shop.order_cancelled", _clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);

            await _paymentsOrders.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await _paymentsOrders.AbandonUnitOfWorkAsync().ConfigureAwait(false);
            throw;
        }

        _logger.LogInformation(
            "Order provisioned for placed shop order {OrderId}: {AmountKopecks} kopecks owed.",
            payload.OrderId.Value, payload.TotalKopecks);
    }

    // A shop order deleted between placement and drain leaves no line items to name — the order still
    // gets provisioned (the debt is real regardless), just with a generic description rather than one
    // this handler cannot produce.
    private static string Describe(FlowOS.Modules.Shop.Domain.Aggregates.Order? order)
    {
        if (order is null || order.LineItems.Count == 0)
            return "Shop order";

        return order.LineItems.Count == 1
            ? $"{order.LineItems[0].ProductName} ×{order.LineItems[0].Quantity}"
            : $"{order.LineItems[0].ProductName} + {order.LineItems.Count - 1} more";
    }

    private sealed record OrderPlacedPayload(
        GuidValue TenantId,
        GuidValue OrderId,
        GuidValue ClientId,
        long TotalKopecks,
        DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}
