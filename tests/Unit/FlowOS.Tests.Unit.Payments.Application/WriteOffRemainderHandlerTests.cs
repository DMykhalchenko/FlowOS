// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// DEC-430 (#12087) — the payee writes off what a part-paid order still owes: one WriteOff row for exactly the remainder, and the order reads settled.
public sealed class WriteOffRemainderHandlerTests
{
    private const string Subject = "booking-12087";
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 20, 0, 0, TimeSpan.Zero);
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private static readonly PlatformActorId Teacher = new(Guid.NewGuid());
    private static readonly PlatformActorId Host = new(Guid.NewGuid());

    private readonly TenantId _tenant = TenantId.New();
    private readonly IOrderRepository _orders = Substitute.For<IOrderRepository>();
    private readonly IPaymentRepository _payments = Substitute.For<IPaymentRepository>();
    private readonly List<Payment> _ledger = [];
    private Payment? _added;

    public WriteOffRemainderHandlerTests()
    {
        _payments.TrySaveChangesAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>()).Returns(true);
        _payments.AddAsync(Arg.Do<Payment>(p => _added = p), Arg.Any<CancellationToken>());
    }

    private WriteOffRemainderHandler Handler() => new(_orders, _payments, new FixedClock(Now));

    private Order Seed(ConnectionOwner? payee = null)
    {
        var order = Order.Create(_tenant, payee ?? ConnectionOwner.Studio(_tenant), Client, Subject, 50_000, "Хатха-йога", Now.AddDays(-1));
        _orders.FindAsync(order.Id, _tenant, Arg.Any<CancellationToken>()).Returns(order);
        _payments.GetByOrderAsync(order.Id, _tenant, Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<IReadOnlyList<Payment>>(_ledger));
        return order;
    }

    private Payment Cash(Order order, long kopecks)
    {
        var cash = Payment.Create(_tenant, order.Id, Client, Subject, kopecks, "Хатха-йога", SettlementKind.Cash);
        cash.Accept("cash", Now.AddHours(-2));
        _ledger.Add(cash);
        _payments.FindByProviderOrderRefAsync(_tenant, Subject, Arg.Any<CancellationToken>()).Returns(cash);
        return cash;
    }

    private WriteOffRemainderCommand Command(Order order, ConnectionOwner? acting = null, TenantId? tenant = null) =>
        new(tenant ?? _tenant, acting ?? ConnectionOwner.Studio(_tenant), order.Id, Host);

    [Fact]
    public async Task APartPaidOrder_IsWrittenOffByItsRemainder_AndReadsSettled()
    {
        var order = Seed();
        Cash(order, 30_000);

        await Handler().HandleAsync(Command(order), default);

        Assert.NotNull(_added);
        Assert.Equal(SettlementKind.WriteOff, _added.Kind);
        Assert.Equal(20_000, _added.AmountKopecks);
        Assert.Equal(PaymentStatus.Accepted, _added.Status);
        Assert.Equal(WriteOffRemainderHandler.Method, _added.AcceptedMethod);
        Assert.Equal(order.Id, _added.OrderId);
        Assert.Equal(LiqPayAttemptReference.DeskRef(Subject, 0), _added.ProviderOrderRef);
        Assert.Equal(0, order.OutstandingKopecks([.. _ledger.Append(_added).Select(SettlementLine.From)]));
        Assert.False(order.IsVoided);
    }

    [Fact]
    public async Task AnOrderNothingWasTakenFor_IsWrittenOffWhole_UnderItsOwnReference()
    {
        var order = Seed();

        await Handler().HandleAsync(Command(order), default);

        Assert.Equal(50_000, _added!.AmountKopecks);
        Assert.Equal(Subject, _added.ProviderOrderRef);
    }

    [Fact]
    public async Task TheOrdersLock_IsTakenBeforeItIsRead()
    {
        var order = Seed();
        Cash(order, 30_000);

        await Handler().HandleAsync(Command(order), default);

        Received.InOrder(() =>
        {
            _orders.LockOrderAsync(_tenant, order.Id, Arg.Any<CancellationToken>());
            _orders.FindAsync(order.Id, _tenant, Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task WhileAnOnlineAttemptCanStillSettle_ItIsRefused_AndNothingIsAdded()
    {
        var order = Seed();
        Cash(order, 30_000);
        _ledger.Add(Payment.Create(_tenant, order.Id, Client, $"{Subject}:r:1", 20_000, "Хатха-йога", provider: PaymentProvider.LiqPay));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().HandleAsync(Command(order), default));

        Assert.Equal("payment.checkout_still_open", ex.Message);
        await _payments.DidNotReceive().AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ASettledOrder_IsRefused_AndNothingIsAdded()
    {
        var order = Seed();
        Cash(order, 50_000);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().HandleAsync(Command(order), default));

        Assert.Equal("payment.order_already_settled", ex.Message);
        await _payments.DidNotReceive().AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AVoidedOrder_IsRefused()
    {
        var order = Seed();
        order.Void([], "host.dismissed", Now);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().HandleAsync(Command(order), default));

        Assert.Equal("payment.order_voided", ex.Message);
        await _payments.DidNotReceive().AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    // INV-PAY-040 — on a class in a rented hall the order is the teacher's: the hall's host is refused, the teacher writes off.
    [Fact]
    public async Task APractitionersOrder_IsWrittenOffOnlyByThePayee()
    {
        var order = Seed(ConnectionOwner.Practitioner(Teacher));
        Cash(order, 30_000);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().HandleAsync(Command(order), default));
        Assert.Equal("payment.actor_not_payee", ex.Message);
        await _payments.DidNotReceive().AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());

        await Handler().HandleAsync(Command(order, ConnectionOwner.Practitioner(Teacher)), default);
        Assert.Equal(20_000, _added!.AmountKopecks);
    }

    [Fact]
    public async Task AnotherStudio_CannotReachTheOrder()
    {
        var order = Seed();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().HandleAsync(Command(order, tenant: TenantId.New()), default));

        Assert.Equal("payment.order_not_found", ex.Message);
    }

    [Fact]
    public async Task ALostSaveRace_AnswersAsAlreadyRecorded()
    {
        var order = Seed();
        Cash(order, 30_000);
        _payments.TrySaveChangesAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>()).Returns(false);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().HandleAsync(Command(order), default));

        Assert.Equal("payment.order_already_recorded", ex.Message);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
