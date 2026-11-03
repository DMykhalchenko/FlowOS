// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #9386 — the host takes an unpaid order off «Оплати → Потребує дії» without recording a payment that did not happen.
public sealed class DismissUnpaidOrderHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 3, 12, 0, 0, TimeSpan.Zero);
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());

    private readonly TenantId _tenant = TenantId.New();
    private readonly IOrderRepository _orders = Substitute.For<IOrderRepository>();
    private readonly IPaymentRepository _payments = Substitute.For<IPaymentRepository>();

    private DismissUnpaidOrderHandler Handler() => new(_orders, _payments, new FixedClock(Now));

    private Order Seed(TenantId? tenant = null, ConnectionOwner? payee = null, params Payment[] settlements)
    {
        var owner = tenant ?? _tenant;
        var order = Order.Create(owner, payee ?? ConnectionOwner.Studio(owner), Client, "booking-9386", 30_000, "Хатха-йога", Now.AddDays(-90));
        order.ClearDomainEvents();
        _orders.FindAsync(order.Id, owner, Arg.Any<CancellationToken>()).Returns(order);
        _payments.GetByOrderAsync(order.Id, owner, Arg.Any<CancellationToken>()).Returns(settlements);
        return order;
    }

    private DismissUnpaidOrderCommand Command(Order order, TenantId? tenant = null, ConnectionOwner? acting = null)
    {
        var owner = tenant ?? _tenant;
        return new DismissUnpaidOrderCommand(owner, acting ?? ConnectionOwner.Studio(owner), order.Id);
    }

    [Fact]
    public async Task TheHost_DismissesAnUnpaidOrder_ItReadsZeroAndRecordsNoPayment()
    {
        var order = Seed();

        await Handler().HandleAsync(Command(order), default);

        Assert.True(order.IsVoided);
        Assert.Equal(DismissUnpaidOrderHandler.ReasonCode, order.VoidReason);
        Assert.Equal(0, order.OutstandingKopecks([]));
        Assert.Single(order.DomainEvents.OfType<OrderVoided>());
        await _payments.DidNotReceive().AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
        await _orders.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DismissingTwice_IsANoOp()
    {
        var order = Seed();
        await Handler().HandleAsync(Command(order), default);
        order.ClearDomainEvents();

        await Handler().HandleAsync(Command(order), default);

        Assert.Empty(order.DomainEvents);
    }

    [Fact]
    public async Task AnOrderWithMoneyCollected_IsRefused_AndStaysADebt()
    {
        var charge = Payment.Create(_tenant, OrderId.New(), Client, "booking-9386", 10_000, "Хатха-йога", provider: PaymentProvider.LiqPay);
        charge.MarkCompleted("callback", Now);
        var order = Seed(settlements: charge);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().HandleAsync(Command(order), default));

        Assert.Equal("payment.order_has_settlements", ex.Message);
        Assert.False(order.IsVoided);
        await _orders.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnotherStudiosHost_CannotReachTheOrder()
    {
        var order = Seed();
        var other = TenantId.New();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().HandleAsync(Command(order, tenant: other), default));

        Assert.Equal(DomainErrorCodes.Payment.OrderNotFoundForRefund, ex.Message);
        Assert.False(order.IsVoided);
    }

    [Fact]
    public async Task OnlyThePayee_MayDismiss_NotTheVenueOfAPractitionersOrder()
    {
        var practitioner = ConnectionOwner.Practitioner(PlatformActorId.New());
        var order = Seed(payee: practitioner);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().HandleAsync(Command(order), default));

        Assert.Equal(DomainErrorCodes.Payment.ActorNotPayee, ex.Message);
        Assert.False(order.IsVoided);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
