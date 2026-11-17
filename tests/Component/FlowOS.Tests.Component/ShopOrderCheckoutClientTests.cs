// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #6488 — ShopOrderCheckoutClient is a thin composition over the EXISTING GetOutstandingOrdersInWindowQuery
// (ADR-0014: resolved from a fresh IServiceScopeFactory child scope, mirroring HostPaymentClient's own
// shape), so these exercise a real DI container (fake repositories underneath) rather than faking the
// handler directly — the query's own balance/settlement behaviour is already covered by
// OutstandingOrdersInWindowTests; these cover only what this client adds: the shop-order-only filter and
// the per-client scoping the page's picker needs.
public sealed class ShopOrderCheckoutClientTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly Guid Client = Guid.NewGuid();
    private static readonly DateTimeOffset Stamp = new(2026, 11, 17, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task OnlyShopOrders_AreReturned_OtherSubjectRefsAreFilteredOut()
    {
        var shopOrder = Order.Create(
            Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(Client),
            ShopOrderPaymentOrderId.For(Guid.NewGuid()), 15000, "Килимок для йоги ×2", DateTimeOffset.UtcNow);
        var bookingOrder = Order.Create(
            Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(Client),
            "booking-1", 30000, "Хатха-йога", DateTimeOffset.UtcNow);

        var result = await GetOutstandingOrdersAsync([shopOrder, bookingOrder]);

        var order = Assert.Single(result);
        Assert.Equal("Килимок для йоги ×2", order.Description);
        Assert.Equal(15000, order.OutstandingKopecks);
    }

    [Fact]
    public async Task OnlyThePickedClientsOrders_AreReturned()
    {
        var thisClientsOrder = Order.Create(
            Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(Client),
            ShopOrderPaymentOrderId.For(Guid.NewGuid()), 15000, "Килимок для йоги ×2", DateTimeOffset.UtcNow);
        var anotherClientsOrder = Order.Create(
            Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(Guid.NewGuid()),
            ShopOrderPaymentOrderId.For(Guid.NewGuid()), 20000, "Блок для йоги", DateTimeOffset.UtcNow);

        var result = await GetOutstandingOrdersAsync([thisClientsOrder, anotherClientsOrder]);

        Assert.Equal("Килимок для йоги ×2", Assert.Single(result).Description);
    }

    [Fact]
    public async Task ASettledShopOrder_IsNotReturned()
    {
        var order = Order.Create(
            Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(Client),
            ShopOrderPaymentOrderId.For(Guid.NewGuid()), 15000, "Килимок для йоги ×2", DateTimeOffset.UtcNow);
        var paid = Payment.Create(Tenant, order.Id, PaymentClientId.ForCrmClient(Client), "manual:1", 15000, order.Description, SettlementKind.Cash);
        paid.Accept("cash", DateTimeOffset.UtcNow);

        var result = await GetOutstandingOrdersAsync([order], [paid]);

        Assert.Empty(result);
    }

    [Fact]
    public async Task APartiallySettledShopOrder_ReportsOnlyTheRemainder()
    {
        var order = Order.Create(
            Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(Client),
            ShopOrderPaymentOrderId.For(Guid.NewGuid()), 15000, "Килимок для йоги ×2", DateTimeOffset.UtcNow);
        var part = Payment.Create(Tenant, order.Id, PaymentClientId.ForCrmClient(Client), "manual:1", 5000, order.Description, SettlementKind.Cash);
        part.Accept("cash", DateTimeOffset.UtcNow);

        var result = await GetOutstandingOrdersAsync([order], [part]);

        Assert.Equal(10000, Assert.Single(result).OutstandingKopecks);
    }

    [Fact]
    public async Task NoOrdersForTheClient_ReturnsAnEmptyList_NotAnError()
    {
        var result = await GetOutstandingOrdersAsync([]);

        Assert.Empty(result);
    }

    // #10600 review — «paid» is found, never inferred from the absence of a debt.
    [Fact]
    public async Task APaidShopOrder_IsInThePaidSet()
    {
        var shopOrderId = Guid.NewGuid();
        var order = Order.Create(
            Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(Client), ShopOrderPaymentOrderId.For(shopOrderId), 15000, "Килимок", Stamp);
        var paid = Payment.Create(Tenant, order.Id, PaymentClientId.ForCrmClient(Client), "manual:1", 15000, order.Description, SettlementKind.Cash);
        paid.Accept("cash", Stamp);

        var result = await GetPaidAsync([order], [paid], [shopOrderId]);

        Assert.Contains(shopOrderId, result);
    }

    [Fact]
    public async Task AnOwingShopOrder_IsNotInThePaidSet()
    {
        var shopOrderId = Guid.NewGuid();
        var order = Order.Create(
            Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(Client), ShopOrderPaymentOrderId.For(shopOrderId), 15000, "Килимок", Stamp);

        var result = await GetPaidAsync([order], [], [shopOrderId]);

        Assert.DoesNotContain(shopOrderId, result);
    }

    // The control: an order with NO Payments order (not provisioned yet) owes nothing in the outstanding list, and must still not read as paid.
    [Fact]
    public async Task AShopOrderWithNoPaymentsOrder_IsNotInThePaidSet()
    {
        var shopOrderId = Guid.NewGuid();

        var result = await GetPaidAsync([], [], [shopOrderId]);

        Assert.DoesNotContain(shopOrderId, result);
    }

    private static async Task<IReadOnlySet<Guid>> GetPaidAsync(IReadOnlyList<Order> orders, IReadOnlyList<Payment> settlements, IReadOnlyCollection<Guid> shopOrderIds)
    {
        var orderRepo = Substitute.For<IOrderRepository>();
        orderRepo.GetByTenantInWindowAsync(Tenant, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(orders);
        orderRepo.FindBySubjectRefAsync(Tenant, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => orders.FirstOrDefault(o => o.SubjectRefs.Contains(call.ArgAt<string>(1))));
        var paymentRepo = Substitute.For<IPaymentRepository>();
        paymentRepo.GetByOrderAsync(Arg.Any<OrderId>(), Tenant, Arg.Any<CancellationToken>()).Returns(settlements);

        var services = new ServiceCollection();
        services.AddSingleton(orderRepo);
        services.AddSingleton(paymentRepo);
        services.AddScoped<GetOutstandingOrdersInWindowQueryHandler>();
        services.AddScoped<FlowOS.Modules.Payments.Application.Orders.OrderProvisioner>();
        await using var provider = services.BuildServiceProvider();

        var sut = new ShopOrderCheckoutClient(provider.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System);
        return await sut.GetPaidOrderIdsAsync(Tenant, shopOrderIds, CancellationToken.None);
    }

    private static async Task<IReadOnlyList<CheckoutableShopOrderDto>> GetOutstandingOrdersAsync(
        IReadOnlyList<Order> orders, IReadOnlyList<Payment>? settlements = null)
    {
        var orderRepo = Substitute.For<IOrderRepository>();
        orderRepo.GetByTenantInWindowAsync(Tenant, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(orders);
        var paymentRepo = Substitute.For<IPaymentRepository>();
        paymentRepo.GetByOrderAsync(Arg.Any<OrderId>(), Tenant, Arg.Any<CancellationToken>())
            .Returns(settlements ?? []);

        var services = new ServiceCollection();
        services.AddSingleton(orderRepo);
        services.AddSingleton(paymentRepo);
        services.AddScoped<GetOutstandingOrdersInWindowQueryHandler>();
        await using var provider = services.BuildServiceProvider();

        var sut = new ShopOrderCheckoutClient(provider.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System);
        return await sut.GetOutstandingOrdersAsync(Tenant, Client, CancellationToken.None);
    }
}
