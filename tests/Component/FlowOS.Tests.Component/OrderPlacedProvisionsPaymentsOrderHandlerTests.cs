using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using ShopOrder = FlowOS.Modules.Shop.Domain.Aggregates.Order;
using ShopOrderId = FlowOS.Modules.Shop.Domain.ValueObjects.OrderId;
using ShopOrderLineItem = FlowOS.Modules.Shop.Domain.Aggregates.OrderLineItem;
using ShopOrderPlaced = FlowOS.Modules.Shop.Domain.Events.OrderPlaced;
using ShopOrderRepository = FlowOS.Modules.Shop.Application.Queries.IOrderRepository;
using ShopClientId = FlowOS.Modules.Shop.Domain.ValueObjects.ShopClientId;
using ShopProductId = FlowOS.Modules.Shop.Domain.ValueObjects.ProductId;

namespace FlowOS.Tests.Component;

// #6088 / #5950 (owner ruling) — a shop order gets a real settlement story the moment it is placed, the
// same way OrderOnBookingConfirmedHandlerTests covers the booking case. The payload is produced by
// SERIALIZING THE REAL OrderPlaced event, never hand-written JSON — a fixture shaped to its own decoder
// proves nothing.
public sealed class OrderPlacedProvisionsPaymentsOrderHandlerTests
{
    private readonly TenantId _tenant = TenantId.New();
    private readonly Guid _orderId = Guid.NewGuid();
    private readonly Guid _clientId = Guid.NewGuid();

    [Fact]
    public async Task PlacedOrder_ProvisionsAnOrderForWhatItTotals()
    {
        var payments = PaymentsOrderRepository();
        var shopOrder = APlacedOrder(("Килимок для йоги", 1, 45000));

        await Handler(payments, shopOrder).HandleAsync(Message(45000), CancellationToken.None);

        var order = Captured(payments);
        Assert.Equal(45000, order.AmountDueKopecks);
        Assert.Equal(ShopOrderPaymentOrderId.For(_orderId), order.CurrentSubjectRef);
        Assert.Equal(ConnectionOwner.Studio(_tenant), order.Payee);
        await payments.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // #9172 — a drain batch shares this scope: a failed save abandons the unit (lock released, unsaved order dropped) before it fails.
    [Fact]
    public async Task AFailedSave_AbandonsTheUnitOfWork_AndStillFails()
    {
        var payments = PaymentsOrderRepository();
        payments.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromException(new InvalidOperationException("save failed")));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(payments, APlacedOrder(("Килимок для йоги", 1, 45000))).HandleAsync(Message(45000), CancellationToken.None));

        await payments.Received(1).AbandonUnitOfWorkAsync();
    }

    [Fact]
    public async Task SingleLineItem_NamesTheProductInTheDescription()
    {
        var payments = PaymentsOrderRepository();
        var shopOrder = APlacedOrder(("Килимок для йоги", 2, 45000));

        await Handler(payments, shopOrder).HandleAsync(Message(45000), CancellationToken.None);

        Assert.Equal("Килимок для йоги ×2", Captured(payments).Description);
    }

    [Fact]
    public async Task MultipleLineItems_NamesTheFirstAndCountsTheRest()
    {
        var payments = PaymentsOrderRepository();
        var shopOrder = APlacedOrder(("Килимок для йоги", 1, 45000), ("Блок для йоги", 2, 20000));

        await Handler(payments, shopOrder).HandleAsync(Message(85000), CancellationToken.None);

        Assert.Equal("Килимок для йоги + 1 more", Captured(payments).Description);
    }

    // The shop order was deleted between placement and drain (or the query legitimately returns null for
    // some other reason) — the debt is still real and must still be provisioned, just without a product
    // name to name it by.
    [Fact]
    public async Task ShopOrderGoneAtDrainTime_StillProvisions_WithAGenericDescription()
    {
        var payments = PaymentsOrderRepository();

        await Handler(payments, order: null).HandleAsync(Message(45000), CancellationToken.None);

        var order = Captured(payments);
        Assert.Equal("Shop order", order.Description);
        Assert.Equal(45000, order.AmountDueKopecks);
    }

    // Outbox delivery is at-least-once. A replay must not write a second debt.
    [Fact]
    public async Task Replay_LeavesTheExistingOrderExactlyAsItStands()
    {
        var existing = Order.Create(
            _tenant, ConnectionOwner.Studio(_tenant), PaymentClientId.ForCrmClient(_clientId),
            ShopOrderPaymentOrderId.For(_orderId), 45000, "Килимок для йоги ×1", DateTimeOffset.UtcNow);

        var payments = PaymentsOrderRepository();
        payments.FindBySubjectRefAsync(_tenant, ShopOrderPaymentOrderId.For(_orderId), Arg.Any<CancellationToken>())
            .Returns(existing);

        await Handler(payments, APlacedOrder(("Килимок для йоги", 1, 60000)))
            .HandleAsync(Message(45000), CancellationToken.None);

        Assert.Equal(45000, existing.AmountDueKopecks);
        await payments.DidNotReceive().AddAsync(Arg.Any<Order>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ClientWithAPlatformIdentity_IsBilledAsThatActor()
    {
        var actorId = Guid.NewGuid();
        var payments = PaymentsOrderRepository();
        var client = Client.Create(_tenant, "Marta", "Doroshenko", "m@example.com", gdprConsentGiven: true);
        client.Link(new PlatformActorId(actorId));

        await Handler(payments, APlacedOrder(("Килимок", 1, 45000)), client)
            .HandleAsync(Message(45000), CancellationToken.None);

        Assert.Equal(actorId, Captured(payments).ClientId.Value);
    }

    [Fact]
    public async Task UnlinkedWalkIn_IsBilledUnderTheirCrmId()
    {
        var payments = PaymentsOrderRepository();

        await Handler(payments, APlacedOrder(("Килимок", 1, 45000))).HandleAsync(Message(45000), CancellationToken.None);

        Assert.Equal(_clientId, Captured(payments).ClientId.Value);
    }

    private ShopOrder APlacedOrder(params (string Name, int Quantity, long UnitPriceKopecks)[] items)
        => ShopOrder.Place(
            _tenant, new ShopClientId(_clientId),
            items.Select(i => new ShopOrderLineItem(ShopProductId.New(), i.Name, i.Quantity, i.UnitPriceKopecks)),
            DateTimeOffset.UtcNow);

    private OutboxMessage Message(long totalKopecks) =>
        OutboxMessage.For(
            _tenant,
            typeof(ShopOrderPlaced).FullName!,
            JsonSerializer.Serialize(new ShopOrderPlaced(_tenant, new ShopOrderId(_orderId), new ShopClientId(_clientId), totalKopecks, DateTimeOffset.UtcNow)),
            DateTimeOffset.UtcNow);

    private OrderPlacedProvisionsPaymentsOrderHandler Handler(
        IOrderRepository paymentsOrders, ShopOrder? order, Client? client = null)
    {
        var shopOrders = Substitute.For<ShopOrderRepository>();
        shopOrders.FindAsync(Arg.Any<ShopOrderId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(order);

        var clients = Substitute.For<IClientRepository>();
        clients.FindAsync(new ClientId(_clientId), _tenant, Arg.Any<CancellationToken>()).Returns(client);

        return new OrderPlacedProvisionsPaymentsOrderHandler(
            paymentsOrders, new OrderProvisioner(paymentsOrders), shopOrders, new PaymentPayerResolver(clients),
            NoPayments(), TimeProvider.System,
            NullLogger<OrderPlacedProvisionsPaymentsOrderHandler>.Instance);
    }

    // #12371 — the cancellation was handled first and found no order, so the creator must leave no debt on the cancelled order.
    [Fact]
    public async Task AShopOrderAlreadyCancelled_GetsItsDebtVoided()
    {
        var payments = PaymentsOrderRepository();
        var shopOrder = APlacedOrder(("Килимок", 1, 45000));
        shopOrder.Cancel(new DateTimeOffset(2030, 1, 5, 9, 0, 0, TimeSpan.Zero));

        await Handler(payments, shopOrder).HandleAsync(Message(45000), CancellationToken.None);

        Assert.True(Captured(payments).IsVoided);
    }

    private static FlowOS.Modules.Payments.Application.Queries.IPaymentRepository NoPayments()
    {
        var payments = Substitute.For<FlowOS.Modules.Payments.Application.Queries.IPaymentRepository>();
        payments.GetByOrderAsync(default, default, default).ReturnsForAnyArgs(new List<Payment>());
        return payments;
    }

    private static IOrderRepository PaymentsOrderRepository()
    {
        var orders = Substitute.For<IOrderRepository>();
        orders.FindBySubjectRefAsync(Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((Order?)null);
        return orders;
    }

    private static Order Captured(IOrderRepository orders) =>
        (Order)orders.ReceivedCalls()
            .First(c => c.GetMethodInfo().Name == nameof(IOrderRepository.AddAsync))
            .GetArguments()[0]!;
}
