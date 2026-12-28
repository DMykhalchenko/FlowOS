// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Shop.Application.Commands;
using FlowOS.Web.Payments;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using ShopOrder = FlowOS.Modules.Shop.Domain.Aggregates.Order;
using ShopOrderLineItem = FlowOS.Modules.Shop.Domain.Aggregates.OrderLineItem;
using ShopOrderRepository = FlowOS.Modules.Shop.Application.Queries.IOrderRepository;
using ShopClientId = FlowOS.Modules.Shop.Domain.ValueObjects.ShopClientId;
using ShopProductId = FlowOS.Modules.Shop.Domain.ValueObjects.ProductId;
using ShopOrderStatus = FlowOS.Modules.Shop.Domain.Aggregates.OrderStatus;

namespace FlowOS.Tests.Component;

// #7514 / DEC-287 item 3 — «Отримати N ₴ і видати»: settle in Payments, then issue in Shop. Real handlers over fake repositories.
public sealed class ShopOrderCollectAndIssueTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly Guid Client = Guid.NewGuid();
    private static readonly DateTimeOffset Stamp = new(2026, 11, 17, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task AnUnpaidOrder_IsSettledInFull_ThenIssued()
    {
        var f = new Fixture(paidKopecks: 0);

        var result = await f.Sut.CollectCashAndIssueAsync(Tenant, f.ShopOrder.Id.Value, CancellationToken.None);

        Assert.Equal(15000, result.SettledKopecks);
        Assert.False(result.AlreadyIssued);
        await f.Payments.Received(1).AddAsync(Arg.Is<Payment>(p => p.AmountKopecks == 15000), Arg.Any<CancellationToken>());
        Assert.Equal(ShopOrderStatus.Issued, f.ShopOrder.Status);
    }

    [Fact]
    public async Task APaidOrder_SettlesNothingAgain_AndIsIssued()
    {
        var f = new Fixture(paidKopecks: 15000);

        var result = await f.Sut.CollectCashAndIssueAsync(Tenant, f.ShopOrder.Id.Value, CancellationToken.None);

        Assert.Equal(0, result.SettledKopecks);
        await f.Payments.DidNotReceive().AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
        Assert.Equal(ShopOrderStatus.Issued, f.ShopOrder.Status);
    }

    [Fact]
    public async Task ARepeatOfTheSameRequest_SettlesOnce_AndIssuesOnce()
    {
        var f = new Fixture(paidKopecks: 0);

        await f.Sut.CollectCashAndIssueAsync(Tenant, f.ShopOrder.Id.Value, CancellationToken.None);
        var second = await f.Sut.CollectCashAndIssueAsync(Tenant, f.ShopOrder.Id.Value, CancellationToken.None);

        Assert.Equal(0, second.SettledKopecks);
        Assert.True(second.AlreadyIssued);
        await f.Payments.Received(1).AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AFailedIssue_LeavesTheSettlement_AndTheOrderToBeIssued()
    {
        var f = new Fixture(paidKopecks: 0, failSaveOfShop: true);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => f.Sut.CollectCashAndIssueAsync(Tenant, f.ShopOrder.Id.Value, CancellationToken.None));

        await f.Payments.Received(1).AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
        Assert.Equal(15000, f.SettledKopecks);
    }

    // Brushka's review of #10618: an order past the 90-day look-back must still be settled before it is issued, never issued unpaid.
    [Fact]
    public async Task AnOrderOlderThanTheLookBack_IsStillSettled_BeforeItIsIssued()
    {
        var f = new Fixture(paidKopecks: 0, outsideWindow: true);

        var result = await f.Sut.CollectCashAndIssueAsync(Tenant, f.ShopOrder.Id.Value, CancellationToken.None);

        Assert.Equal(15000, result.SettledKopecks);
        Assert.Equal(15000, f.SettledKopecks);
        Assert.Equal(ShopOrderStatus.Issued, f.ShopOrder.Status);
    }

    [Fact]
    public async Task AnOrderWithNoPaymentsOrder_IsRefused_AndNotIssued()
    {
        var f = new Fixture(paidKopecks: 0, provisioned: false);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => f.Sut.CollectCashAndIssueAsync(Tenant, f.ShopOrder.Id.Value, CancellationToken.None));

        Assert.NotEqual(ShopOrderStatus.Issued, f.ShopOrder.Status);
    }

    [Fact]
    public async Task AWaitingOrder_PaidAtTheDesk_IsConfirmed_ThenIssued()
    {
        var f = new Fixture(paidKopecks: 0);
        Wait(f.ShopOrder);

        await f.Sut.CollectCashAndIssueAsync(Tenant, f.ShopOrder.Id.Value, CancellationToken.None);

        Assert.Equal(ShopOrderStatus.Issued, f.ShopOrder.Status);
    }

    [Theory]
    [InlineData(15000, ShopOrderStatus.Confirmed)]
    [InlineData(5000, ShopOrderStatus.Pending)]
    [InlineData(0, ShopOrderStatus.Pending)]
    public async Task ASettlement_ConfirmsAWaitingOrder_OnlyWhenNothingIsOwed(long paidKopecks, ShopOrderStatus expected)
    {
        var f = new Fixture(paidKopecks);
        Wait(f.ShopOrder);

        await f.SettleAsync(ShopOrderPaymentOrderId.For(f.ShopOrder.Id.Value));

        Assert.Equal(expected, f.ShopOrder.Status);
    }

    [Fact]
    public async Task ASettlementOfSomethingElse_TouchesNoOrder()
    {
        var f = new Fixture(paidKopecks: 15000);
        Wait(f.ShopOrder);

        await f.SettleAsync("booking-" + Guid.NewGuid());

        Assert.Equal(ShopOrderStatus.Pending, f.ShopOrder.Status);
    }

    // Placement still creates Confirmed orders (#9392, layer 2 changes that).
    private static void Wait(ShopOrder order) =>
        typeof(ShopOrder).GetProperty(nameof(ShopOrder.Status))!.SetValue(order, ShopOrderStatus.Pending);

    private sealed class Fixture
    {
        private IServiceProvider _provider = null!;

        public Task SettleAsync(string subjectRef)
        {
            var scope = _provider.CreateScope().ServiceProvider;
            var handler = new ShopOrderConfirmOnPaymentAcceptedHandler(
                scope.GetRequiredService<OrderProvisioner>(), Payments, scope.GetRequiredService<ConfirmOrderHandler>());
            var payload = System.Text.Json.JsonSerializer.Serialize(new { TenantId = new { Tenant.Value }, OrderId = subjectRef });
            return handler.HandleAsync(
                OutboxMessage.For(Tenant, handler.EventType, payload, Stamp), CancellationToken.None);
        }

        public ShopOrder ShopOrder { get; }
        public IPaymentRepository Payments { get; } = Substitute.For<IPaymentRepository>();
        public long SettledKopecks { get; private set; }
        public ShopOrderCheckoutClient Sut { get; }

        public Fixture(long paidKopecks, bool provisioned = true, bool failSaveOfShop = false, bool outsideWindow = false)
        {
            ShopOrder = ShopOrder.Place(
                Tenant, new ShopClientId(Client), [new ShopOrderLineItem(ShopProductId.New(), "Килимок", 1, 15000)], Stamp);
            var subjectRef = ShopOrderPaymentOrderId.For(ShopOrder.Id.Value);
            var order = Order.Create(
                Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(Client), subjectRef, 15000, "Килимок", Stamp);

            var settlements = new List<Payment>();
            if (paidKopecks > 0)
            {
                var paid = Payment.Create(Tenant, order.Id, PaymentClientId.ForCrmClient(Client), subjectRef, paidKopecks, "Килимок", SettlementKind.Cash);
                paid.Accept("cash", Stamp);
                settlements.Add(paid);
            }

            var orders = Substitute.For<IOrderRepository>();
            orders.GetByTenantInWindowAsync(Tenant, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
                .Returns(_ => provisioned && !outsideWindow ? new List<Order> { order } : []);
            orders.FindBySubjectRefAsync(Tenant, subjectRef, Arg.Any<CancellationToken>()).Returns(_ => provisioned ? order : null);

            Payments.GetByOrderAsync(Arg.Any<OrderId>(), Tenant, Arg.Any<CancellationToken>()).Returns(_ => settlements.ToList());
            Payments.FindByProviderOrderRefAsync(Tenant, subjectRef, Arg.Any<CancellationToken>())
                .Returns(_ => settlements.FirstOrDefault());
            Payments.TrySaveChangesAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>()).Returns(true);
            Payments.AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>()).Returns(call =>
            {
                var added = call.Arg<Payment>();
                settlements.Add(added);
                SettledKopecks += added.AmountKopecks;
                return Task.CompletedTask;
            });

            var shop = Substitute.For<ShopOrderRepository>();
            shop.FindAsync(Arg.Any<FlowOS.Modules.Shop.Domain.ValueObjects.OrderId>(), Tenant, Arg.Any<CancellationToken>()).Returns(ShopOrder);
            if (failSaveOfShop)
                shop.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns<Task>(_ => throw new InvalidOperationException("boom"));

            var services = new ServiceCollection();
            services.AddSingleton(orders);
            services.AddSingleton(Payments);
            services.AddSingleton(shop);
            services.AddSingleton(TimeProvider.System);
            services.AddScoped<GetOutstandingOrdersInWindowQueryHandler>();
            services.AddScoped<OrderProvisioner>();
            services.AddScoped<RecordOfflinePaymentHandler>();
            services.AddScoped<IssueOrderHandler>();
            services.AddScoped<ConfirmOrderHandler>();
            var provider = services.BuildServiceProvider();
            _provider = provider;
            Sut = new ShopOrderCheckoutClient(provider.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System);
        }
    }
}
