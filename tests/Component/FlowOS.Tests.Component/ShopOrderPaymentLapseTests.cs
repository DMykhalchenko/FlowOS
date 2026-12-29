// SPDX-License-Identifier: Apache-2.0
using System.Diagnostics.Metrics;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Shop.Application.Commands;
using FlowOS.Modules.Shop.Domain.Aggregates;
using FlowOS.Modules.Shop.Domain.ValueObjects;
using FlowOS.Web.Payments;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;
using IShopOrderRepository = FlowOS.Modules.Shop.Application.Queries.IOrderRepository;
using IShopProductRepository = FlowOS.Modules.Shop.Application.Queries.IProductRepository;
using PaymentsOrder = FlowOS.Modules.Payments.Domain.Aggregates.Order;
using ShopOrder = FlowOS.Modules.Shop.Domain.Aggregates.Order;

namespace FlowOS.Tests.Component;

// #9392 (DEC-445) — an unpaid shop order lapses after three days; a paid one is confirmed instead; the student's keys reach only their own order.
public sealed class ShopOrderPaymentLapseTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Person = new(Guid.NewGuid());

    private readonly IShopOrderRepository _shop = Substitute.For<IShopOrderRepository>();
    private readonly IShopProductRepository _products = Substitute.For<IShopProductRepository>();
    private readonly FlowOS.Modules.Payments.Application.Queries.IOrderRepository _orders =
        Substitute.For<FlowOS.Modules.Payments.Application.Queries.IOrderRepository>();
    private readonly IPaymentRepository _payments = Substitute.For<IPaymentRepository>();
    private readonly IClientRepository _clients = Substitute.For<IClientRepository>();

    private ShopOrder Waiting()
    {
        var order = ShopOrder.Place(Tenant, new ShopClientId(Guid.NewGuid()), [new OrderLineItem(ProductId.New(), "Килимок", 1, 85_000)], Now.AddDays(-4));
        _shop.FindAsync(order.Id, Tenant, Arg.Any<CancellationToken>()).Returns(order);
        _shop.GetPendingPlacedBeforeAsync(Now - ShopOrder.PaymentWindow, Arg.Is(0), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([order]);
        return order;
    }

    private void Settle(ShopOrder order, long kopecks)
    {
        var subjectRef = ShopOrderPaymentOrderId.For(order.Id.Value);
        var client = PaymentClientId.ForCrmClient(order.ClientId.Value);
        var owed = PaymentsOrder.Create(Tenant, ConnectionOwner.Studio(Tenant), client, subjectRef, 85_000, "Килимок", Now.AddDays(-4));
        var paid = Payment.Create(Tenant, owed.Id, client, "manual:1", kopecks, "Килимок", SettlementKind.Cash);
        paid.Accept("cash", Now.AddDays(-1));
        _orders.FindBySubjectRefAsync(Tenant, subjectRef, Arg.Any<CancellationToken>()).Returns(owed);
        _payments.GetByOrderAsync(owed.Id, Tenant, Arg.Any<CancellationToken>()).Returns([paid]);
    }

    private ServiceProvider Services() => Registrations().BuildServiceProvider();

    private ServiceCollection Registrations()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_shop);
        services.AddSingleton(_products);
        services.AddSingleton(_orders);
        services.AddSingleton(_payments);
        services.AddSingleton(_clients);
        services.AddSingleton<TimeProvider>(new PinnedClock(Now));
        services.AddScoped<OrderProvisioner>();
        services.AddScoped<ConfirmOrderHandler>();
        services.AddScoped<CancelOrderHandler>();
        return services;
    }

    private async Task SweepAsync()
    {
        await using var provider = Services();
        var registration = new WorkerHeartbeatRegistration(
            typeof(ShopOrderPaymentLapseWorker), "shop-order-payment-lapse", ShopOrderPaymentLapseWorker.SweepInterval,
            WorkerHeartbeatServiceCollectionExtensions.StalenessThresholdFor(
                ShopOrderPaymentLapseWorker.SweepInterval, WorkerHeartbeatServiceCollectionExtensions.DefaultStalenessFactor));
        var registry = new WorkerHeartbeatRegistry(
            TimeProvider.System, new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<IMeterFactory>());
        var worker = new ShopOrderPaymentLapseWorker(
            new WorkerHeartbeatContext(registry, [registration]), provider.GetRequiredService<IServiceScopeFactory>(),
            new PinnedClock(Now), NullLogger<ShopOrderPaymentLapseWorker>.Instance);

        await worker.SweepAsync(CancellationToken.None);
    }

    [Fact]
    public async Task AnUnpaidOrderOlderThanTheWindow_IsCancelled()
    {
        var order = Waiting();

        await SweepAsync();

        Assert.Equal(OrderStatus.Cancelled, order.Status);
    }

    [Fact]
    public async Task AFullPageOfPartlyPaidOrders_DoesNotKeepNewerOnesFromLapsing()
    {
        var newer = Waiting();
        var partly = Enumerable.Range(0, 200).Select(_ => Waiting()).ToList();
        partly.ForEach(order => Settle(order, 10_000));
        _shop.GetPendingPlacedBeforeAsync(Now - ShopOrder.PaymentWindow, Arg.Is(0), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(partly);
        _shop.GetPendingPlacedBeforeAsync(Now - ShopOrder.PaymentWindow, Arg.Is(200), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([newer]);

        await SweepAsync();

        Assert.Equal(OrderStatus.Cancelled, newer.Status);
        Assert.All(partly, order => Assert.Equal(OrderStatus.Pending, order.Status));
    }

    [Fact]
    public async Task APartlyPaidOrder_IsLeftForTheSpaceToDecide()
    {
        var order = Waiting();
        Settle(order, 10_000);

        await SweepAsync();

        Assert.Equal(OrderStatus.Pending, order.Status);
    }

    [Fact]
    public async Task APaidOrderStillWaitingForItsConfirmation_IsConfirmed_NotCancelled()
    {
        var order = Waiting();
        Settle(order, 85_000);

        await SweepAsync();

        Assert.Equal(OrderStatus.Confirmed, order.Status);
    }

    [Fact]
    public async Task SomebodyElsesOrder_CannotBeCancelledOrPaid()
    {
        var order = Waiting();
        await using var provider = Services();
        var sut = new StudentShopOrderClient(provider.GetRequiredService<IServiceScopeFactory>());

        var refused = await sut.CancelAsync(Person, Tenant.Value, order.Id.Value, CancellationToken.None);
        var checkout = await sut.PayAsync(Person, Tenant.Value, order.Id.Value, "https://example.test/", CancellationToken.None);

        Assert.Equal("shop.order_not_cancellable", refused);
        Assert.Equal("shop.order_not_found", checkout.ErrorCode);
        Assert.Equal(OrderStatus.Pending, order.Status);
    }

    [Theory]
    [InlineData(0, 85_000)]
    [InlineData(10_000, 75_000)]
    public async Task TheBuyersCard_CarriesWhatIsLeftAndWhatIsPaid(long paid, long due)
    {
        var client = Client.CreateLinked(Tenant, Person, "a@example.com", "Олена");
        var order = ShopOrder.Place(Tenant, new ShopClientId(client.Id.Value), [new OrderLineItem(ProductId.New(), "Килимок", 1, 85_000)], Now.AddDays(-4));
        _clients.GetByLinkedActorAcrossTenantsAsync(Person, Arg.Any<CancellationToken>()).Returns([client]);
        _shop.GetByClientAsync(Tenant, Arg.Any<ShopClientId>(), Arg.Any<CancellationToken>()).Returns([order]);
        if (paid > 0)
            Settle(order, paid);
        var services = Registrations();
        services.AddSingleton(Substitute.For<ITenantRepository>());
        services.AddScoped(_ => new GenerateOnlineCheckoutHandler(Substitute.For<IPaymentProviderConnectionRepository>(), null!, null!));
        await using var provider = services.BuildServiceProvider();

        var row = Assert.Single(await new StudentShopOrderClient(provider.GetRequiredService<IServiceScopeFactory>()).GetWaitingAsync(Person, CancellationToken.None));

        Assert.Equal((due, paid), (row.DueKopecks, row.PaidKopecks));
    }

    private sealed class PinnedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
