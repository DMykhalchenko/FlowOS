// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Shop.Application.Commands;
using FlowOS.Modules.Shop.Domain.Aggregates;
using FlowOS.Modules.Shop.Domain.ValueObjects;
using FlowOS.Web.Payments;
using NSubstitute;
using IPaymentOrderRepository = FlowOS.Modules.Payments.Application.Queries.IOrderRepository;
using IProductRepository = FlowOS.Modules.Shop.Application.Queries.IProductRepository;
using IShopOrderRepository = FlowOS.Modules.Shop.Application.Queries.IOrderRepository;
using PaymentsOrder = FlowOS.Modules.Payments.Domain.Aggregates.Order;
using ShopOrder = FlowOS.Modules.Shop.Domain.Aggregates.Order;

namespace FlowOS.Tests.Component;

// #9392 — «Скасувати борг» on a shop order's debt takes the order that was waiting for that money with it.
public sealed class ShopOrderCancelOnDebtDismissedTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);

    private readonly IShopOrderRepository _shop = Substitute.For<IShopOrderRepository>();
    private readonly IProductRepository _products = Substitute.For<IProductRepository>();
    private readonly IPaymentOrderRepository _debts = Substitute.For<IPaymentOrderRepository>();

    [Fact]
    public async Task ADismissedDebt_CancelsTheWaitingOrder()
    {
        var order = Waiting();

        await HandleAsync(Debt(order), "host.dismissed");

        Assert.Equal(OrderStatus.Cancelled, order.Status);
    }

    [Fact]
    public async Task AConfirmedOrder_KeepsItsGoodsWhenTheDebtIsDismissed()
    {
        var order = Waiting();
        order.Confirm(Now);

        await HandleAsync(Debt(order), "host.dismissed");

        Assert.Equal(OrderStatus.Confirmed, order.Status);
    }

    [Fact]
    public async Task ADebtVoidedForAnotherReason_IsNotThisHandlersBusiness()
    {
        var order = Waiting();

        await HandleAsync(Debt(order), "shop.order_cancelled");

        Assert.Equal(OrderStatus.Pending, order.Status);
    }

    private ShopOrder Waiting()
    {
        var order = ShopOrder.Place(Tenant, new ShopClientId(Guid.NewGuid()), [new OrderLineItem(ProductId.New(), "Килимок", 1, 85_000)], Now.AddDays(-1));
        _shop.FindAsync(order.Id, Tenant, Arg.Any<CancellationToken>()).Returns(order);
        return order;
    }

    private PaymentsOrder Debt(ShopOrder order)
    {
        var debt = PaymentsOrder.Create(Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(order.ClientId.Value),
            ShopOrderPaymentOrderId.For(order.Id.Value), 85_000, "Килимок", Now.AddDays(-1));
        _debts.FindAsync(debt.Id, Tenant, Arg.Any<CancellationToken>()).Returns(debt);
        return debt;
    }

    private Task HandleAsync(PaymentsOrder debt, string reason) =>
        new ShopOrderCancelOnDebtDismissedHandler(_debts, _shop, new CancelOrderHandler(_shop, _products)).HandleAsync(
            OutboxMessage.For(Tenant, typeof(OrderVoided).FullName!, JsonSerializer.Serialize(new OrderVoided(Tenant, debt.Id, reason, Now)), Now),
            CancellationToken.None);
}
