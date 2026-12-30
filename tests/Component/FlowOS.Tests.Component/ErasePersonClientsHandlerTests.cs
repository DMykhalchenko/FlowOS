// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;
using FlowOS.Web.Privacy;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-303 item 2 (#7556): an executed deletion erases the person's clients in EVERY space, with the payer records billed under the account.
public sealed class ErasePersonClientsHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 16, 12, 0, 0, TimeSpan.Zero);

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static (ErasePersonClientsHandler Handler, IClientRepository Clients, IOrderRepository Orders, IPaymentRepository Payments)
        Build(PlatformActorId actor, IReadOnlyList<Client> linked, PaymentClientId billedUnder, Order order, Payment payment)
    {
        var clients = Substitute.For<IClientRepository>();
        clients.GetByLinkedActorAcrossTenantsAsync(actor, Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<Client>>([.. linked.Where(c => !c.IsErased)]));
        foreach (var c in linked)
            clients.FindAsync(c.Id, c.TenantId, Arg.Any<CancellationToken>()).Returns(c);

        var methods = Substitute.For<IStoredPaymentMethodRepository>();
        methods.GetByClientAsync(Arg.Any<TenantId>(), Arg.Any<PaymentClientId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<StoredPaymentMethod>>([]));
        var orders = Substitute.For<IOrderRepository>();
        orders.GetByClientAsync(Arg.Any<PaymentClientId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<Order>>(call.Arg<PaymentClientId>() == billedUnder ? [order] : []));
        var payments = Substitute.For<IPaymentRepository>();
        payments.GetByClientAsync(Arg.Any<PaymentClientId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<Payment>>(call.Arg<PaymentClientId>() == billedUnder ? [payment] : []));

        var resolver = new PaymentPayerResolver(clients);
        var handler = new ErasePersonClientsHandler(
            clients, resolver,
            new EraseStoredPaymentTokensHandler(methods),
            new ErasePaymentRecordsForClientHandler(orders, payments, Substitute.For<IDiscountCouponRepository>(), new FixedClock()),
            new EraseClientDataHandler(clients, new FixedClock()));
        return (handler, clients, orders, payments);
    }

    [Fact]
    public async Task EveryClientOfTheAccount_InEverySpace_IsErased_AndTheLedgerBilledUnderTheAccountIsAnonymised()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var spaceA = TenantId.New();
        var spaceB = TenantId.New();
        var inA = Client.CreateLinked(spaceA, actor, "ann@example.com", "Ann Teststudent");
        var inB = Client.CreateLinked(spaceB, actor, "ann@example.com", "Ann Teststudent");
        var payer = PaymentClientId.ForPlatformActor(actor);
        var order = Order.Create(spaceA, ConnectionOwner.Studio(spaceA), payer, "booking-7556", 10000, "Хатха-йога", Now, "Ann Teststudent");
        var payment = Payment.Create(spaceA, order.Id, payer, "order-7556", 10000, "Хатха-йога", clientDisplayName: "Ann Teststudent");
        var (handler, _, _, _) = Build(actor, [inA, inB], payer, order, payment);

        var erased = await handler.HandleAsync(actor, CancellationToken.None);

        Assert.Equal(2, erased);
        Assert.True(inA.IsErased);
        Assert.True(inB.IsErased);
        Assert.Null(inA.LinkedActorId);
        Assert.Equal(string.Empty, order.Description);
        Assert.Null(payment.ClientDisplayName);
    }

    [Fact]
    public async Task TheLedgerTheHostRecordedUnderTheClientId_IsAnonymisedToo_ThoughTheClientIsLinkedToTheAccount()
    {
        // #12067 — the host's desk, comp and pay-link paths bill ForCrmClient whatever the link, so the erase looks under both ids.
        var actor = new PlatformActorId(Guid.NewGuid());
        var space = TenantId.New();
        var client = Client.CreateLinked(space, actor, "ann@example.com", "Ann Teststudent");
        var hostRecorded = PaymentClientId.ForCrmClient(client.Id.Value);
        var order = Order.Create(space, ConnectionOwner.Studio(space), hostRecorded, "booking-12067", 10000, "Хатха-йога", Now, "Ann Teststudent");
        var payment = Payment.Create(space, order.Id, hostRecorded, "order-12067", 10000, "Хатха-йога", clientDisplayName: "Ann Teststudent");
        var (handler, _, _, _) = Build(actor, [client], hostRecorded, order, payment);

        await handler.HandleAsync(actor, CancellationToken.None);

        Assert.True(client.IsErased);
        Assert.Equal(string.Empty, order.Description);
        Assert.Null(payment.ClientDisplayName);
    }

    [Fact]
    public async Task ARedelivery_FindsNothingLeft_AndChangesNothing()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var space = TenantId.New();
        var client = Client.CreateLinked(space, actor, "ann@example.com", "Ann Teststudent");
        var payer = PaymentClientId.ForPlatformActor(actor);
        var order = Order.Create(space, ConnectionOwner.Studio(space), payer, "booking-7556-r", 10000, "Хатха-йога", Now, "Ann Teststudent");
        var payment = Payment.Create(space, order.Id, payer, "order-7556-r", 10000, "Хатха-йога", clientDisplayName: "Ann Teststudent");
        var (handler, _, _, _) = Build(actor, [client], payer, order, payment);

        await handler.HandleAsync(actor, CancellationToken.None);
        var again = await handler.HandleAsync(actor, CancellationToken.None);

        Assert.Equal(0, again);
        Assert.True(client.IsErased);
    }
}
