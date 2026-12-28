// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Domain.Aggregates;
using FlowOS.Modules.Shop.Domain.Events;
using FlowOS.Modules.Shop.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Shop.Domain;

public sealed class OrderIssueAndLowStockTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 11, 17, 10, 0, 0, TimeSpan.Zero);

    private static Order PlacedOrder()
    {
        var order = Order.Place(
            Tenant, new ShopClientId(Guid.NewGuid()), [new OrderLineItem(ProductId.New(), "Килимок", 1, 120_000)], Now);
        order.Confirm(Now);
        return order;
    }

    [Fact]
    public void Place_LeavesTheOrderWaitingForItsMoney_AndItCannotBeHandedOver()
    {
        var order = Order.Place(
            Tenant, new ShopClientId(Guid.NewGuid()), [new OrderLineItem(ProductId.New(), "Килимок", 1, 120_000)], Now);

        Assert.Equal(OrderStatus.Pending, order.Status);
        Assert.Equal("shop.order_not_issuable", Assert.Throws<InvalidOperationException>(() => order.Issue(Now)).Message);
    }

    [Fact]
    public void Issue_MarksConfirmedOrderIssuedAndRaisesTheEvent()
    {
        var order = PlacedOrder();
        order.Issue(Now.AddHours(1));

        Assert.Equal(OrderStatus.Issued, order.Status);
        Assert.Equal(Now.AddHours(1), order.IssuedAt);
        Assert.Contains(order.DomainEvents, e => e is OrderIssued issued && issued.OrderId == order.Id);
    }

    [Fact]
    public void Issue_Twice_IsRefused()
    {
        var order = PlacedOrder();
        order.Issue(Now);

        var ex = Assert.Throws<InvalidOperationException>(() => order.Issue(Now.AddMinutes(1)));
        Assert.Equal("shop.order_already_issued", ex.Message);
        Assert.Equal(Now, order.IssuedAt);
    }

    [Fact]
    public void Issue_CancelledOrder_IsRefused()
    {
        var order = PlacedOrder();
        order.Cancel(Now);

        var ex = Assert.Throws<InvalidOperationException>(() => order.Issue(Now));
        Assert.Equal("shop.order_not_issuable", ex.Message);
    }

    [Fact]
    public void Cancel_IssuedOrder_IsRefused()
    {
        var order = PlacedOrder();
        order.Issue(Now);

        var ex = Assert.Throws<InvalidOperationException>(() => order.Cancel(Now));
        Assert.Equal("shop.order_not_cancellable", ex.Message);
    }

    [Fact]
    public void OrderStatus_NumbersAreStable()
    {
        Assert.Equal(1, (int)OrderStatus.Pending);
        Assert.Equal(2, (int)OrderStatus.Confirmed);
        Assert.Equal(3, (int)OrderStatus.Cancelled);
        Assert.Equal(4, (int)OrderStatus.Issued);
    }

    [Theory]
    [InlineData(5, 3, false)]
    [InlineData(2, 3, true)]
    [InlineData(3, 3, true)]
    [InlineData(1, 3, true)]
    [InlineData(0, 3, false)]
    public void IsLowStock_NeedsAThresholdAndStockLeft(int stock, int threshold, bool expected)
    {
        var product = Product.Create(Tenant, "Ремінь", "Інвентар", 28_000, stock);
        product.SetLowStockThreshold(threshold);

        Assert.Equal(expected, product.IsLowStock);
        Assert.Equal(expected, ProductDto.From(product).IsLowStock);
    }

    [Fact]
    public void IsLowStock_WithoutThreshold_IsFalse()
    {
        var product = Product.Create(Tenant, "Ремінь", "Інвентар", 28_000, 1);

        Assert.Null(product.LowStockThreshold);
        Assert.False(product.IsLowStock);
    }

    [Fact]
    public void SetLowStockThreshold_Negative_IsRefusedAndNullClears()
    {
        var product = Product.Create(Tenant, "Ремінь", "Інвентар", 28_000, 1);
        var ex = Assert.Throws<InvalidOperationException>(() => product.SetLowStockThreshold(-1));
        Assert.Equal("shop.product_low_threshold_invalid", ex.Message);

        product.SetLowStockThreshold(3);
        product.SetLowStockThreshold(null);
        Assert.Null(product.LowStockThreshold);
    }
}
