// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// #12069 layer 2 — «Зарахувати» and «Повернути» of one late-settled row. A provider refund saves its Pending attempt as a NEW row, so the credit's own
// row version never moves: without a lock shared by both, a credit that asked «no refund pending» a moment before still saved, and the money went back
// while the seat or membership stayed given. Under the order's lock the refund waits for the credit's commit, then reads the row Completed and refuses.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class LateSettlementCreditRefundLockTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Moment = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_credit_lock_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new PaymentsDbContext(Options());
        await ctx.Database.MigrateAsync();
        await OutboxSchema.EnsureCreatedAsync(_connectionString);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>()
            .UseNpgsql(_connectionString)
            .AddInterceptors(new DomainEventOutboxInterceptor(TimeProvider.System))
            .Options;

    // A monobank payment declined, lapsed, then settled: RefundOwed for LateSettlementAfterFailure — the row «Зарахувати» and «Повернути» are both offered on.
    private async Task<(OrderId Order, PaymentId Payment)> LateSettledAsync()
    {
        await using var ctx = new PaymentsDbContext(Options());
        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(Guid.NewGuid()), $"booking-{Guid.NewGuid()}", 50000, "Йога", Moment);
        var payment = Payment.Create(Tenant, order.Id, order.ClientId, $"pay-{Guid.NewGuid():N}", 50000, "Йога", provider: PaymentProvider.Monobank);
        payment.AttachMonobankInvoice(new MonobankInvoiceId($"inv-{Guid.NewGuid():N}"), "https://pay.example/inv", Moment);
        payment.MarkFailedByMonobank("mono.decline", "{}", Moment);
        payment.LapseAfterFailure(Moment.AddMinutes(1));
        payment.MarkCompletedByMonobankAfterFailure("{}", Moment.AddMinutes(4));
        await new OrderRepository(ctx).AddAsync(order, CancellationToken.None);
        await new PaymentRepository(ctx).AddAsync(payment, CancellationToken.None);
        await ctx.SaveChangesAsync();
        return (order.Id, payment.Id);
    }

    [Fact]
    public async Task TheOrderId_IsReadWithoutTrackingThePayment()
    {
        var (orderId, paymentId) = await LateSettledAsync();
        await using var ctx = new PaymentsDbContext(Options());

        var found = await new PaymentRepository(ctx).FindOrderIdAsync(paymentId, Tenant, CancellationToken.None);
        var otherTenant = await new PaymentRepository(ctx).FindOrderIdAsync(paymentId, TenantId.New(), CancellationToken.None);

        Assert.Equal(orderId, found);
        Assert.Null(otherTenant);
        Assert.Empty(ctx.ChangeTracker.Entries());
    }

    [Fact]
    public async Task ARefundStartedWhileTheCreditHoldsTheLock_WaitsForIt_ThenIsRefused_AndNoMoneyGoesBack()
    {
        var (orderId, paymentId) = await LateSettledAsync();
        var provider = Substitute.For<IRefundProvider>();
        provider.Provider.Returns(PaymentProvider.Monobank);
        provider.RefundAsync(Arg.Any<RefundReference>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RefundResult(RefundOutcome.ConfirmedSuccess)));

        // The credit side, as HostPaymentClient.CreditLateSettlementAsync runs it: the lock, then the row asked, then (after the booking or the
        // membership is given back in other modules) the credit's save, which commits the lock.
        await using var creditCtx = new PaymentsDbContext(Options());
        var creditOrders = new OrderRepository(creditCtx);
        var creditPayments = new PaymentRepository(creditCtx);
        await creditOrders.LockOrderAsync(Tenant, orderId, CancellationToken.None);
        var row = await creditPayments.FindAsync(paymentId, Tenant, CancellationToken.None);
        var ledger = await creditPayments.GetByOrderAsync(orderId, Tenant, CancellationToken.None);
        row!.EnsureLateSettlementCreditable(ledger);

        var refund = Task.Factory.StartNew(async () =>
        {
            await using var refundCtx = new PaymentsDbContext(Options());
            return await new SettleRefundHandler(new PaymentRepository(refundCtx), new OrderRepository(refundCtx), new RefundProviderRegistry([provider]))
                .HandleAsync(new SettleRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), paymentId, null, "host_refund"), CancellationToken.None);
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();

        using var timer = new CancellationTokenSource();
        await Task.WhenAny(refund, Task.Delay(TimeSpan.FromSeconds(1), timer.Token));
        await timer.CancelAsync();
        Assert.False(refund.IsCompleted, "the refund did not wait for the order's lock");

        row.CreditLateSettlement(Moment.AddDays(1), ledger);
        Assert.True(await creditPayments.TrySaveConcurrentlyAsync(row, CancellationToken.None));

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => refund);
        Assert.Equal("payment.refund_requires_refund_owed", refused.Message);
        await provider.DidNotReceive().RefundAsync(Arg.Any<RefundReference>(), Arg.Any<long>(), Arg.Any<CancellationToken>());

        await using var reader = new PaymentsDbContext(Options());
        Assert.Equal(PaymentStatus.Completed, (await reader.Payments.SingleAsync(p => p.Id == paymentId)).Status);
        Assert.False(await reader.Payments.AnyAsync(p => p.OrderId == orderId && p.Kind == SettlementKind.Refund));
    }
}
