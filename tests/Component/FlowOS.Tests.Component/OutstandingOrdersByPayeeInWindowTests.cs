using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #6293 — the Teacher facet's payee-scoped twin of OutstandingOrdersInWindowTests. The handler logic
// (outstanding-ness derived from settlements, ADR-0017) is identical to the tenant-scoped query; what's
// new is that a payee's orders span MULTIPLE tenants (one per studio hotelled at), so each order's
// settlements must be looked up against ITS OWN TenantId, not one shared tenant.
public sealed class OutstandingOrdersByPayeeInWindowTests
{
    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly PaymentClientId _client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private readonly DateTimeOffset _from = DateTimeOffset.UtcNow.AddDays(-7);
    private readonly DateTimeOffset _to = DateTimeOffset.UtcNow.AddDays(1);
    private ConnectionOwner Payee => ConnectionOwner.Practitioner(_teacher);

    // The reason this handler cannot share a naive test double with the tenant-scoped one: two orders
    // from the SAME payee, each at a DIFFERENT studio, must each resolve their settlements against
    // THEIR OWN tenant — a fake keyed on a single shared TenantId would hide a bug where the handler
    // asked every order about the wrong studio's ledger.
    [Fact]
    public async Task OrdersAtDifferentStudios_AreEachOwedTheirOwnRemainder()
    {
        var studioA = TenantId.New();
        var studioB = TenantId.New();
        var orderA = Order.Create(studioA, Payee, _client, "class-a", 25000, "Клас А", DateTimeOffset.UtcNow);
        var orderB = Order.Create(studioB, Payee, _client, "class-b", 40000, "Клас Б", DateTimeOffset.UtcNow);
        var partialAtB = Payment.Create(studioB, orderB.Id, _client, "manual:1", 15000, orderB.Description, SettlementKind.Cash, "Клієнт");
        partialAtB.Accept("cash", DateTimeOffset.UtcNow);

        var orderRepo = Substitute.For<IOrderRepository>();
        orderRepo.GetByPayeeInWindowAsync(Payee, _from, _to, Arg.Any<CancellationToken>()).Returns([orderA, orderB]);

        var paymentRepo = Substitute.For<IPaymentRepository>();
        paymentRepo.GetByOrderAsync(orderA.Id, studioA, Arg.Any<CancellationToken>()).Returns(Array.Empty<Payment>());
        paymentRepo.GetByOrderAsync(orderB.Id, studioB, Arg.Any<CancellationToken>()).Returns([partialAtB]);

        var handler = new GetOutstandingOrdersByPayeeInWindowQueryHandler(orderRepo, paymentRepo);
        var result = await handler.HandleAsync(new GetOutstandingOrdersByPayeeInWindowQuery(Payee, _from, _to), CancellationToken.None);

        Assert.Equal(2, result.Count);
        var debtA = Assert.Single(result, d => d.SubjectRef == "class-a");
        Assert.Equal(25000, debtA.OutstandingKopecks);
        var debtB = Assert.Single(result, d => d.SubjectRef == "class-b");
        Assert.Equal(25000, debtB.OutstandingKopecks);
        Assert.Equal(15000, debtB.SettledKopecks);
    }

    [Fact]
    public async Task AFullySettledOrder_IsNotOwed()
    {
        var studio = TenantId.New();
        var order = Order.Create(studio, Payee, _client, "class-c", 25000, "Клас В", DateTimeOffset.UtcNow);
        var paid = Payment.Create(studio, order.Id, _client, "manual:2", 25000, order.Description, SettlementKind.Cash, "Клієнт");
        paid.Accept("cash", DateTimeOffset.UtcNow);

        var orderRepo = Substitute.For<IOrderRepository>();
        orderRepo.GetByPayeeInWindowAsync(Payee, _from, _to, Arg.Any<CancellationToken>()).Returns([order]);

        var paymentRepo = Substitute.For<IPaymentRepository>();
        paymentRepo.GetByOrderAsync(order.Id, studio, Arg.Any<CancellationToken>()).Returns([paid]);

        var handler = new GetOutstandingOrdersByPayeeInWindowQueryHandler(orderRepo, paymentRepo);
        var result = await handler.HandleAsync(new GetOutstandingOrdersByPayeeInWindowQuery(Payee, _from, _to), CancellationToken.None);

        Assert.Empty(result);
    }
}
