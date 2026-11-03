// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #9386 — the host's «Прибрати»: the order leaves the host's «Потребує дії», and the debt stays a debt.
public sealed class HideDebtHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 3, 12, 0, 0, TimeSpan.Zero);
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());

    private readonly TenantId _tenant = TenantId.New();
    private readonly IOrderRepository _orders = Substitute.For<IOrderRepository>();

    private HideDebtHandler Handler() => new(_orders, new FixedClock(Now));

    private Order Seed(ConnectionOwner? payee = null)
    {
        var order = Order.Create(_tenant, payee ?? ConnectionOwner.Studio(_tenant), Client, "booking-9386", 30_000, "Хатха-йога", Now.AddDays(-90));
        _orders.FindAsync(order.Id, _tenant, Arg.Any<CancellationToken>()).Returns(order);
        return order;
    }

    [Fact]
    public async Task TheHost_HidesAnOrder_AndItStillOwesTheMoney()
    {
        var order = Seed();

        await Handler().HandleAsync(new HideDebtCommand(_tenant, ConnectionOwner.Studio(_tenant), order.Id), default);

        Assert.Equal(Now, order.HostHiddenAt);
        Assert.False(order.IsVoided);
        Assert.Equal(30_000, order.OutstandingKopecks([]));
        await _orders.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HidingTwice_KeepsTheFirstMoment()
    {
        var order = Seed();
        await Handler().HandleAsync(new HideDebtCommand(_tenant, ConnectionOwner.Studio(_tenant), order.Id), default);

        await new HideDebtHandler(_orders, new FixedClock(Now.AddHours(5)))
            .HandleAsync(new HideDebtCommand(_tenant, ConnectionOwner.Studio(_tenant), order.Id), default);

        Assert.Equal(Now, order.HostHiddenAt);
    }

    [Fact]
    public async Task AnotherStudiosHost_CannotReachTheOrder()
    {
        var order = Seed();
        var other = TenantId.New();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Handler().HandleAsync(new HideDebtCommand(other, ConnectionOwner.Studio(other), order.Id), default));

        Assert.Equal(DomainErrorCodes.Payment.OrderNotFoundForRefund, ex.Message);
        Assert.Null(order.HostHiddenAt);
    }

    [Fact]
    public async Task OnlyThePayee_MayHide()
    {
        var order = Seed(payee: ConnectionOwner.Practitioner(PlatformActorId.New()));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Handler().HandleAsync(new HideDebtCommand(_tenant, ConnectionOwner.Studio(_tenant), order.Id), default));

        Assert.Equal(DomainErrorCodes.Payment.ActorNotPayee, ex.Message);
        Assert.Null(order.HostHiddenAt);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
