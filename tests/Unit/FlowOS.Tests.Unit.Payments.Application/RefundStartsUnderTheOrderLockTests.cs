// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #12069 layer 2 — every command that starts a refund of a row takes the order's lock BEFORE its first tracked read of the row, the lock «Зарахувати»
// holds while it asks the row and gives back a booking or a membership. A store hands back a tracked instance unrefreshed, so a read before the lock
// decides on the row as it was before the other side committed. A refusal before the attempt is written drops the lock and the unit's reads, so an
// outbox drain batch sharing the scope does not carry the lock into its next save.
public sealed class RefundStartsUnderTheOrderLockTests
{
    private static readonly TenantId Tenant = TenantId.New();

    private sealed record Rig(IPaymentRepository Payments, IOrderRepository Orders, List<string> Log, Payment Row);

    // A row that is NOT owed back (a fresh Pending charge), so each handler refuses after its first reads: what the log then shows is the order of the
    // lock and the reads, and that the refusal abandoned the unit of work.
    private static Rig Build()
    {
        var log = new List<string>();
        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(Guid.NewGuid()), "booking-12069", 10000, "Хатха-йога",
            new DateTimeOffset(2026, 12, 3, 9, 0, 0, TimeSpan.Zero), "Ann Teststudent");
        var row = Payment.Create(Tenant, order.Id, order.ClientId, "order-12069", 10000, "Хатха-йога", provider: PaymentProvider.Monobank);

        var payments = Substitute.For<IPaymentRepository>();
        payments.FindOrderIdAsync(row.Id, Tenant, Arg.Any<CancellationToken>()).Returns(_ => { log.Add("order id, untracked"); return Task.FromResult<OrderId?>(order.Id); });
        payments.FindAsync(row.Id, Tenant, Arg.Any<CancellationToken>()).Returns(_ => { log.Add("read"); return Task.FromResult<Payment?>(row); });
        payments.GetByOrderAsync(order.Id, Tenant, Arg.Any<CancellationToken>()).Returns(_ => { log.Add("read"); return Task.FromResult<IReadOnlyList<Payment>>([row]); });

        var orders = Substitute.For<IOrderRepository>();
        orders.LockOrderAsync(Tenant, order.Id, Arg.Any<CancellationToken>()).Returns(_ => { log.Add("lock"); return Task.CompletedTask; });
        orders.FindAsync(order.Id, Tenant, Arg.Any<CancellationToken>()).Returns(_ => { log.Add("read"); return Task.FromResult<Order?>(order); });
        orders.AbandonUnitOfWorkAsync().Returns(_ => { log.Add("abandon"); return Task.CompletedTask; });

        return new Rig(payments, orders, log, row);
    }

    private static SettleRefundHandler Settle(Rig rig) => new(rig.Payments, rig.Orders, Substitute.For<IRefundProviderRegistry>());

    // The lock comes after the untracked read of the order id and before every tracked read, and the refusal ends with the unit of work abandoned.
    private static void AssertLockedFirst(Rig rig)
    {
        Assert.Equal(["order id, untracked", "lock", "read"], rig.Log.Take(3));
        Assert.Equal("abandon", rig.Log[^1]);
    }

    [Fact]
    public async Task AProviderRefund_TakesTheOrderLockBeforeItReadsTheRow_AndARefusalReleasesIt()
    {
        var rig = Build();

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Settle(rig).HandleAsync(
            new SettleRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), rig.Row.Id, null, "host_refund"), CancellationToken.None));

        Assert.Equal("payment.refund_requires_refund_owed", refused.Message);
        AssertLockedFirst(rig);
        await rig.Payments.DidNotReceive().AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ARefundByTheChosenWay_TakesTheOrderLockBeforeItReadsTheRow_AndARefusalReleasesIt()
    {
        var rig = Build();
        var policies = Substitute.For<ITenantPaymentPolicyRepository>();
        var handler = new RefundByChosenWayHandler(rig.Payments, rig.Orders, policies, Settle(rig), TimeProvider.System);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new RefundByChosenWayCommand(Tenant, ConnectionOwner.Studio(Tenant), rig.Row.Id, null, "host_settled", "host-1"), CancellationToken.None));

        Assert.Equal("payment.refund_requires_refund_owed", refused.Message);
        AssertLockedFirst(rig);
        await rig.Payments.DidNotReceive().AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ATerminalRefund_TakesTheOrderLockBeforeItReadsTheRow_AndARefusalReleasesIt()
    {
        var rig = Build();
        var deeplinks = Substitute.For<IMonobankTerminalDeeplinkBuilder>();
        deeplinks.IsConfigured.Returns(true);
        var handler = new StartMonobankTerminalRefundHandler(rig.Payments, rig.Orders, Substitute.For<IPaymentProviderConnectionRepository>(),
            Substitute.For<IPaymentProviderCredentialResolver>(), Substitute.For<IMonobankTerminalApiClient>(), deeplinks);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new StartMonobankTerminalRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), rig.Row.Id, null, "host_refund", "https://callback.test"),
            CancellationToken.None));

        Assert.Equal("payment.refund_provider_unsupported", refused.Message);
        AssertLockedFirst(rig);
        await rig.Payments.DidNotReceive().AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    // The order id is learned without tracking the row: a store's default answers it through FindAsync, the EF one with AsNoTracking. An unknown
    // payment is refused before any lock is taken.
    [Fact]
    public async Task AnUnknownPayment_IsRefusedBeforeAnyLock()
    {
        var rig = Build();

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Settle(rig).HandleAsync(
            new SettleRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), PaymentId.New(), null, "host_refund"), CancellationToken.None));

        Assert.Equal("payment.not_found", refused.Message);
        await rig.Orders.DidNotReceive().LockOrderAsync(Arg.Any<TenantId>(), Arg.Any<OrderId>(), Arg.Any<CancellationToken>());
    }
}
