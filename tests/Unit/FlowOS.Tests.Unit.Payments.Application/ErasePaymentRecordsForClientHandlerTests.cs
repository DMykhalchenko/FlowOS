using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #8697 — the ledger half of an erasure, beside EraseStoredPaymentTokensHandler.
file sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

public sealed class ErasePaymentRecordsForClientHandlerTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly TenantId OtherStudio = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 10, 27, 12, 0, 0, TimeSpan.Zero);

    private readonly SeedableOrderRepository _orders = new();
    private readonly SeedablePaymentRepository _payments = new();

    private readonly InMemoryDiscountCoupons _coupons = new();

    private ErasePaymentRecordsForClientHandler Handler => new(_orders, _payments, _coupons, new FixedClock(Now));

    private (Order Order, Payment Payment) Seed(TenantId tenant, PaymentClientId client)
    {
        var order = Order.Create(tenant, ConnectionOwner.Studio(tenant), client, $"booking-{Guid.NewGuid():N}", 30000, "Хатха-йога", Now.AddDays(-1));
        order.BackfillClientDisplayName("Марія Іваненко");
        var payment = Payment.Create(tenant, order.Id, client, $"ref-{Guid.NewGuid():N}", 30000, "Хатха-йога", clientDisplayName: "Марія Іваненко");
        payment.MarkCompleted("{\"payer\":\"Марія\"}", Now.AddHours(-2));
        _orders.Seed(order);
        _payments.Seed(payment);
        return (order, payment);
    }

    [Fact]
    public async Task AnonymisesEveryOrderAndPaymentOfTheClient_AndReportsHowMany()
    {
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var (order, payment) = Seed(Studio, client);
        Seed(Studio, client);

        var result = await Handler.HandleAsync(new ErasePaymentRecordsForClientCommand(Studio, client), CancellationToken.None);

        Assert.Equal(new ErasePaymentRecordsResult(2, 2), result);
        Assert.NotEqual(client, order.ClientId);
        Assert.Null(order.ClientDisplayName);
        Assert.NotEqual(client, payment.ClientId);
        Assert.Null(payment.CallbackData);
    }

    [Fact]
    public async Task StampsTheErasureEvents_WithTheInjectedClock()
    {
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var (order, payment) = Seed(Studio, client);
        order.ClearDomainEvents();
        payment.ClearDomainEvents();

        await Handler.HandleAsync(new ErasePaymentRecordsForClientCommand(Studio, client), CancellationToken.None);

        Assert.Equal(Now, Assert.Single(order.DomainEvents.OfType<FlowOS.Modules.Payments.Domain.Events.OrderClientErased>()).OccurredAt);
        Assert.Equal(Now, Assert.Single(payment.DomainEvents.OfType<FlowOS.Modules.Payments.Domain.Events.PaymentClientErased>()).OccurredAt);
    }

    [Fact]
    public async Task LeavesAnotherClientsRecordsAlone()
    {
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var other = PaymentClientId.ForCrmClient(Guid.NewGuid());
        Seed(Studio, client);
        var (otherOrder, otherPayment) = Seed(Studio, other);

        await Handler.HandleAsync(new ErasePaymentRecordsForClientCommand(Studio, client), CancellationToken.None);

        Assert.Equal(other, otherOrder.ClientId);
        Assert.Equal("Марія Іваненко", otherPayment.ClientDisplayName);
    }

    [Fact]
    public async Task AStudiosRequestDoesNotReachTheSameActorsRowsInAnotherStudio()
    {
        var actor = PaymentClientId.ForPlatformActor(PlatformActorId.New());
        var (here, _) = Seed(Studio, actor);
        var (elsewhere, elsewherePayment) = Seed(OtherStudio, actor);

        var result = await Handler.HandleAsync(new ErasePaymentRecordsForClientCommand(Studio, actor), CancellationToken.None);

        Assert.Equal(new ErasePaymentRecordsResult(1, 1), result);
        Assert.NotEqual(actor, here.ClientId);
        Assert.Equal(actor, elsewhere.ClientId);
        Assert.Equal(actor, elsewherePayment.ClientId);
    }

    [Fact]
    public async Task IsIdempotent_ARepeatChangesNothing()
    {
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        Seed(Studio, client);
        var command = new ErasePaymentRecordsForClientCommand(Studio, client);
        await Handler.HandleAsync(command, CancellationToken.None);

        var second = await Handler.HandleAsync(command, CancellationToken.None);

        Assert.Equal(new ErasePaymentRecordsResult(0, 0), second);
    }

    [Fact]
    public async Task ReportsNothing_ForAClientWithNoRecords()
    {
        var result = await Handler.HandleAsync(
            new ErasePaymentRecordsForClientCommand(Studio, PaymentClientId.ForCrmClient(Guid.NewGuid())), CancellationToken.None);

        Assert.Equal(new ErasePaymentRecordsResult(0, 0), result);
    }

    [Fact]
    public async Task LeavesTheLedgerArithmeticUnchanged()
    {
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var (order, payment) = Seed(Studio, client);
        SettlementLine Line() => new(payment.Kind, payment.AmountKopecks, payment.Status);
        var before = order.OutstandingKopecks([Line()]);

        await Handler.HandleAsync(new ErasePaymentRecordsForClientCommand(Studio, client), CancellationToken.None);

        Assert.Equal(0, before);
        Assert.Equal(before, order.OutstandingKopecks([Line()]));
        Assert.Equal(30000, order.AmountDueKopecks);
        Assert.Equal(30000, payment.AmountKopecks);
    }

    [Fact]
    public async Task Erase_DeletesTheCouponsOfTheClient_InThisStudioOnly()
    {
        var client = Guid.NewGuid();
        var foreign = DiscountCoupon.Issue(TenantId.New(), client, 10, Guid.NewGuid(), Now);
        _coupons.Store.AddRange([DiscountCoupon.Issue(Studio, client, 10, Guid.NewGuid(), Now), foreign]);

        await Handler.HandleAsync(new ErasePaymentRecordsForClientCommand(Studio, PaymentClientId.ForCrmClient(client)), CancellationToken.None);

        Assert.Same(foreign, Assert.Single(_coupons.Store));
    }
}
