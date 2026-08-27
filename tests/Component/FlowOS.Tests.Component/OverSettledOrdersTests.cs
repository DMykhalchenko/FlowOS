using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #3782 — a double-collected credit: OutstandingKopecks < 0, a state Order already models (ADR-0017 /
// DEC-072) but nothing surfaced before this query. These exercise the aggregate's own balance, the same
// way OutstandingOrdersInWindowTests does for the sibling (owed, not over-settled) case.
public sealed class OverSettledOrdersTests
{
    private readonly TenantId _tenant = TenantId.New();
    private readonly PaymentClientId _client = PaymentClientId.ForCrmClient(Guid.NewGuid());

    [Fact]
    public async Task AFullySettledOrder_IsNotOverSettled()
    {
        var order = Order.Create(_tenant, ConnectionOwner.Studio(_tenant), _client, "booking-1", 25000, "Хатха-йога", DateTimeOffset.UtcNow);
        var paid = Settlement(order, 25000, SettlementKind.Cash);

        var result = await Handler(orders: [order], settlements: [paid]).HandleAsync(Query(), CancellationToken.None);

        Assert.Empty(result);
    }

    [Fact]
    public async Task APartiallySettledOrder_IsNotOverSettled()
    {
        var order = Order.Create(_tenant, ConnectionOwner.Studio(_tenant), _client, "booking-2", 90000, "Абонемент", DateTimeOffset.UtcNow);
        var part = Settlement(order, 40000, SettlementKind.Cash);

        var result = await Handler(orders: [order], settlements: [part]).HandleAsync(Query(), CancellationToken.None);

        Assert.Empty(result);
    }

    // The core case: two settlements together exceed what the order was ever priced at — e.g. an online
    // retry landing alongside the stale attempt it replaced (#3655), or a POS row recorded on top of an
    // already-settled online payment.
    [Fact]
    public async Task TwoSettlementsExceedingTheOrder_IsOverSettled()
    {
        var order = Order.Create(_tenant, ConnectionOwner.Studio(_tenant), _client, "booking-3", 25000, "Хатха-йога", DateTimeOffset.UtcNow);
        var online = Settlement(order, 25000, SettlementKind.Charge);
        var pos = Settlement(order, 25000, SettlementKind.Cash);

        var result = await Handler(orders: [order], settlements: [online, pos])
            .HandleAsync(Query(), CancellationToken.None);

        var credit = Assert.Single(result);
        Assert.Equal(-25000, credit.OutstandingKopecks);
        Assert.Equal(50000, credit.SettledKopecks);
        Assert.Equal(25000, credit.AmountDueKopecks);
        Assert.Equal("booking-3", credit.SubjectRef);
    }

    // A Comp still reduces OutstandingKopecks (#3416), so an over-comped order is exactly as real a
    // credit as an overpaid one — the query must not special-case the settlement's Kind.
    [Fact]
    public async Task ACompOnTopOfAFullPayment_IsOverSettled()
    {
        var order = Order.Create(_tenant, ConnectionOwner.Studio(_tenant), _client, "booking-4", 25000, "Хатха-йога", DateTimeOffset.UtcNow);
        var paid = Settlement(order, 25000, SettlementKind.Cash);
        var comp = Settlement(order, 25000, SettlementKind.Comp);

        var result = await Handler(orders: [order], settlements: [paid, comp])
            .HandleAsync(Query(), CancellationToken.None);

        var credit = Assert.Single(result);
        Assert.Equal(-25000, credit.OutstandingKopecks);
    }

    // A voided order always reads 0 (Order.OutstandingKopecks), whatever its settlements say — the
    // control that keeps this query from ever flagging a void as a credit.
    [Fact]
    public async Task AVoidedOrder_IsNeverOverSettled()
    {
        var order = Order.Create(_tenant, ConnectionOwner.Studio(_tenant), _client, "booking-5", 25000, "Хатха-йога", DateTimeOffset.UtcNow);
        var paid = Settlement(order, 25000, SettlementKind.Cash);
        order.Void([], "cancelled", DateTimeOffset.UtcNow);

        var result = await Handler(orders: [order], settlements: [paid]).HandleAsync(Query(), CancellationToken.None);

        Assert.Empty(result);
    }

    private GetOverSettledOrdersQuery Query() => new(_tenant);

    private GetOverSettledOrdersQueryHandler Handler(IReadOnlyList<Order> orders, IReadOnlyList<Payment> settlements)
    {
        var orderRepo = Substitute.For<IOrderRepository>();
        orderRepo.GetByTenantAsync(_tenant, Arg.Any<CancellationToken>()).Returns(orders);

        var paymentRepo = Substitute.For<IPaymentRepository>();
        paymentRepo.GetByOrderAsync(Arg.Any<OrderId>(), _tenant, Arg.Any<CancellationToken>()).Returns(settlements);

        return new GetOverSettledOrdersQueryHandler(orderRepo, paymentRepo);
    }

    private Payment Settlement(Order order, long kopecks, SettlementKind kind)
    {
        var payment = Payment.Create(
            _tenant, order.Id, _client, $"manual:{Guid.NewGuid():N}", kopecks, order.Description, kind, "Марта");
        payment.Accept("cash", DateTimeOffset.UtcNow);
        return payment;
    }
}
