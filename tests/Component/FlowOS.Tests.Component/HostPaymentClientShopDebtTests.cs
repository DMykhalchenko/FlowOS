// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Shop.Domain.Aggregates;
using FlowOS.Modules.Shop.Domain.ValueObjects;
using FlowOS.Web.Payments;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using IShopOrderRepository = FlowOS.Modules.Shop.Application.Queries.IOrderRepository;
using PaymentsOrder = FlowOS.Modules.Payments.Domain.Aggregates.Order;
using ShopOrder = FlowOS.Modules.Shop.Domain.Aggregates.Order;

namespace FlowOS.Tests.Component;

// #9392 — the host's debt row says whether «Скасувати борг» also cancels a shop order: only while that order still waits for the money.
public sealed class HostPaymentClientShopDebtTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task ADebtRow_KnowsWhetherItsShopOrderStillWaits(bool confirmed, bool expected)
    {
        var order = ShopOrder.Place(Tenant, new ShopClientId(Guid.NewGuid()), [new OrderLineItem(ProductId.New(), "Килимок", 1, 85_000)], Now.AddDays(-1));
        if (confirmed)
            order.Confirm(Now);

        var debt = PaymentsOrder.Create(Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(order.ClientId.Value),
            ShopOrderPaymentOrderId.For(order.Id.Value), 85_000, "Килимок ×1", Now.AddDays(-1), "Наталія Д.");

        var orders = Substitute.For<IOrderRepository>();
        orders.GetByTenantInWindowAsync(Tenant, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<PaymentsOrder>>([debt]));
        var payments = Substitute.For<IPaymentRepository>();
        payments.GetByOrderAsync(debt.Id, Tenant, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Payment>>([]));
        var shop = Substitute.For<IShopOrderRepository>();
        shop.FindAsync(order.Id, Tenant, Arg.Any<CancellationToken>()).Returns(order);

        var services = new ServiceCollection();
        services.AddSingleton(orders);
        services.AddSingleton(payments);
        services.AddSingleton(shop);
        services.AddScoped<GetOutstandingOrdersInWindowQueryHandler>();
        var client = new HostPaymentClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), new ServiceCollection().BuildServiceProvider());

        var row = Assert.Single(await client.GetOutstandingInWindowAsync(Tenant.Value, Now.AddDays(-7), Now, CancellationToken.None));

        Assert.Equal(expected, row.ShopOrderWaiting);
    }
}
