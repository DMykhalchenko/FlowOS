// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #10828 layer 4g — «Оплата» of a closed order's record: the real client over the real OrderProvisioner, the stores substituted. Money that landed counts whatever came after it;
// an attempt in flight, a comp and a refund row took nothing; the newest landed payment answers; another tenant's order is not found.
public sealed class ShopOrderSettlementReadTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly Guid Client = Guid.NewGuid();
    private static readonly DateTimeOffset Stamp = new(2026, 11, 17, 9, 0, 0, TimeSpan.Zero);

    private static Order NewOrder(Guid shopOrderId) => Order.Create(
        Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(Client), ShopOrderPaymentOrderId.For(shopOrderId), 15000, "Килимок", Stamp);

    private static Payment Settlement(Order order, string reference, SettlementKind kind = SettlementKind.Charge) =>
        Payment.Create(Tenant, order.Id, PaymentClientId.ForCrmClient(Client), reference, 15000, order.Description, kind);

    [Fact]
    public async Task CashTheStudioAccepted_IsThePayment_ThoughItHasNoCompletedAt()
    {
        var id = Guid.NewGuid();
        var order = NewOrder(id);
        var cash = Settlement(order, "manual:1", SettlementKind.Cash);
        cash.Accept("cash", Stamp.AddMinutes(4));

        var result = await ReadAsync(Tenant, id, [order], [cash]);

        Assert.Equal(new ShopOrderSettlement("cash", null, Stamp.AddMinutes(4)), result);
    }

    [Fact]
    public async Task AChargeStillInFlight_IsNoPayment()
    {
        var id = Guid.NewGuid();
        var order = NewOrder(id);

        var result = await ReadAsync(Tenant, id, [order], [Settlement(order, "lp:1")]);

        Assert.Null(result);
    }

    [Fact]
    public async Task ACompTookNoMoney()
    {
        var id = Guid.NewGuid();
        var order = NewOrder(id);
        var comp = Settlement(order, "comp:1", SettlementKind.Comp);
        comp.Accept("comp", Stamp);

        var result = await ReadAsync(Tenant, id, [order], [comp]);

        Assert.Null(result);
    }

    [Fact]
    public async Task ACashPaymentOwedBack_StillTookTheMoney()
    {
        var id = Guid.NewGuid();
        var order = NewOrder(id);
        var cash = Settlement(order, "manual:1", SettlementKind.Cash);
        cash.Accept("cash", Stamp);
        cash.MarkRefundOwed(RefundOwedReason.ShopOrderCancelled, Stamp.AddHours(1));

        var result = await ReadAsync(Tenant, id, [order], [cash]);

        Assert.Equal(Stamp, result!.At);
    }

    [Fact]
    public async Task OfTwoPayments_TheNewestAnswers()
    {
        var id = Guid.NewGuid();
        var order = NewOrder(id);
        var first = Settlement(order, "manual:1", SettlementKind.Cash);
        first.Accept("cash", Stamp.AddMinutes(1));
        var second = Settlement(order, "manual:2", SettlementKind.Cash);
        second.Accept("terminal:monobank", Stamp.AddMinutes(9));

        var result = await ReadAsync(Tenant, id, [order], [first, second]);

        Assert.Equal("terminal:monobank", result!.AcceptedMethod);
    }

    [Fact]
    public async Task AnotherTenantsOrder_IsNotFound()
    {
        var id = Guid.NewGuid();
        var order = NewOrder(id);
        var cash = Settlement(order, "manual:1", SettlementKind.Cash);
        cash.Accept("cash", Stamp);

        var result = await ReadAsync(TenantId.New(), id, [order], [cash]);

        Assert.Null(result);
    }

    private static async Task<ShopOrderSettlement?> ReadAsync(TenantId asTenant, Guid shopOrderId, IReadOnlyList<Order> orders, IReadOnlyList<Payment> settlements)
    {
        var orderRepo = Substitute.For<IOrderRepository>();
        orderRepo.FindBySubjectRefAsync(Tenant, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => orders.FirstOrDefault(o => o.SubjectRefs.Contains(call.ArgAt<string>(1))));
        var paymentRepo = Substitute.For<IPaymentRepository>();
        paymentRepo.GetByOrderAsync(Arg.Any<OrderId>(), Tenant, Arg.Any<CancellationToken>()).Returns(settlements);

        var services = new ServiceCollection();
        services.AddSingleton(orderRepo);
        services.AddSingleton(paymentRepo);
        services.AddScoped<OrderProvisioner>();
        await using var provider = services.BuildServiceProvider();

        var sut = new ShopOrderCheckoutClient(provider.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System);
        return await sut.GetSettlementAsync(asTenant, shopOrderId, CancellationToken.None);
    }
}
