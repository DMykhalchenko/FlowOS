// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Domain.Aggregates;
using FlowOS.Modules.Shop.Domain.Events;
using FlowOS.Modules.Shop.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Shop.Domain;

public sealed class OrderPaymentTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 17, 10, 0, 0, TimeSpan.Zero);

    private static Order WaitingOrder()
    {
        var order = Order.Place(
            TenantId.New(), new ShopClientId(Guid.NewGuid()), [new OrderLineItem(ProductId.New(), "Килимок", 1, 120_000)], Now);
        // Placement still creates Confirmed orders (#9392, layer 2 changes that).
        typeof(Order).GetProperty(nameof(Order.Status))!.SetValue(order, OrderStatus.Pending);
        return order;
    }

    [Fact]
    public void Confirm_MarksAWaitingOrderConfirmed_Once()
    {
        var order = WaitingOrder();

        order.Confirm(Now.AddHours(1));
        order.Confirm(Now.AddHours(2));

        Assert.Equal(OrderStatus.Confirmed, order.Status);
        Assert.Single(order.DomainEvents.OfType<OrderConfirmed>());
    }

    [Fact]
    public void Confirm_NeverRevivesACancelledOrder()
    {
        var order = WaitingOrder();
        order.Cancel(Now);

        order.Confirm(Now.AddHours(1));

        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Empty(order.DomainEvents.OfType<OrderConfirmed>());
    }

    [Fact]
    public void Cancel_IsAllowedForAWaitingOrder()
    {
        var order = WaitingOrder();

        order.Cancel(Now);

        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Single(order.DomainEvents.OfType<OrderCancelled>());
    }

    [Fact]
    public void Issue_IsRefusedWhileTheOrderWaits()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => WaitingOrder().Issue(Now));

        Assert.Equal("shop.order_not_issuable", ex.Message);
    }
}
