// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// Reproduction from the second Payments audit (#8608, docs/audit/payments-audit.md), AUD-PAYM-019, fixed by #9011 (ADR-0029: an advisory lock
// on the order, taken by RecordRefundHandler before it reads the ledger).
//
// RecordRefundHandler returns an over-settled order's excess and records it as a refund row that is born Completed. It reads the ledger,
// checks the amount against the excess, and inserts. A Completed refund row is outside the partial unique index uq_payments_pending_refund
// (that index covers Pending rows only), so before the fix nothing stood between two requests for the same excess (a double tap, two hosts):
// both passed the check and both inserted.
//
// The race is made deterministic instead of timed: the first request is held at the exact point between its ledger read and its insert, the
// second is started then, and only afterwards is the first released. The audit's first form ran the rival INSIDE that window and waited for
// it; that cannot work once the window is a critical section (the rival waits for the lock the first request holds), so the rival is now
// concurrent and the test waits until it is either blocked on the lock or finished.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class RecordRefundRaceAuditReproTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 29, 9, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_refund_race_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new PaymentsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(_connectionString).Options;

    // An order that owes 10000 and was collected twice (a double-settled desk and online receipt): over-settled by 10000.
    private async Task<(TenantId Tenant, Order Order)> OverSettledOrderAsync()
    {
        var tenant = TenantId.New();
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var order = Order.Create(tenant, ConnectionOwner.Studio(tenant), client, "booking-8608-race", 10000, "Хатха-йога", T0);

        await using var seed = new PaymentsDbContext(Options());
        seed.Orders.Add(order);
        foreach (var reference in new[] { "order-8608-race-a", "order-8608-race-b" })
        {
            var charge = Payment.Create(tenant, order.Id, client, reference, 10000, "Хатха-йога", provider: PaymentProvider.LiqPay);
            charge.MarkCompleted("{}", T0);
            seed.Payments.Add(charge);
        }

        await seed.SaveChangesAsync();
        return (tenant, order);
    }

    private async Task<long> RefundedKopecksAsync(OrderId orderId)
    {
        await using var verify = new PaymentsDbContext(Options());
        return await verify.Payments
            .Where(p => p.OrderId == orderId && p.Kind == SettlementKind.Refund && p.Status == PaymentStatus.Completed)
            .SumAsync(p => p.AmountKopecks);
    }

    [Fact]
    public async Task RecordRefund_LosingTheRaceForTheSameExcess_IsRefused_AndTheExcessIsReturnedOnce()
    {
        var (tenant, order) = await OverSettledOrderAsync();
        var command = new RecordRefundCommand(tenant, ConnectionOwner.Studio(tenant), order.Id, 10000, "returned at the desk", "host-8608");

        var firstAtInsert = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        async Task<Exception?> AskHeldAtInsertAsync()
        {
            await using var ctx = new PaymentsDbContext(Options());
            var inner = new PaymentRepository(ctx);
            var payments = Substitute.For<IPaymentRepository>();
            payments.GetByOrderAsync(Arg.Any<OrderId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(call => inner.GetByOrderAsync(call.ArgAt<OrderId>(0), call.ArgAt<TenantId>(1), call.ArgAt<CancellationToken>(2)));
            payments.AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>())
                .Returns(async call =>
                {
                    firstAtInsert.SetResult();
                    await releaseFirst.Task;
                    await inner.AddAsync(call.Arg<Payment>(), call.ArgAt<CancellationToken>(1));
                });
            payments.SaveChangesAsync(Arg.Any<CancellationToken>())
                .Returns(call => inner.SaveChangesAsync(call.Arg<CancellationToken>()));
            return await TryAsync(new RecordRefundHandler(payments, new OrderRepository(ctx)), command);
        }

        async Task<Exception?> AskPlainAsync()
        {
            await using var ctx = new PaymentsDbContext(Options());
            return await TryAsync(new RecordRefundHandler(new PaymentRepository(ctx), new OrderRepository(ctx)), command);
        }

        var first = Task.Run(AskHeldAtInsertAsync);
        await firstAtInsert.Task.WaitAsync(TimeSpan.FromSeconds(30));
        var second = Task.Run(AskPlainAsync);

        // The second request is either waiting for the order's lock (the fix) or already through (the defect); only then is the first let go.
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (!second.IsCompleted && !await AnyBackendWaitsForAnAdvisoryLockAsync() && waited.Elapsed < TimeSpan.FromSeconds(15))
            await Task.Delay(50);

        releaseFirst.SetResult();
        var refusals = new[] { await first, await second }.Where(e => e is not null).ToList();

        var refunded = await RefundedKopecksAsync(order.Id);
        Assert.True(refunded <= 10000, $"{refunded} kopecks recorded as returned against an excess of 10000 (requests refused: {refusals.Count})");
        Assert.Equal(10000, refunded);
        var refusal = Assert.Single(refusals);
        Assert.IsType<InvalidOperationException>(refusal);
        Assert.Contains("payment.", refusal!.Message);
    }

    private static async Task<Exception?> TryAsync(RecordRefundHandler handler, RecordRefundCommand command)
    {
        try
        {
            await handler.HandleAsync(command, CancellationToken.None);
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    private async Task<bool> AnyBackendWaitsForAnAdvisoryLockAsync()
    {
        await using var conn = new Npgsql.NpgsqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var cmd = new Npgsql.NpgsqlCommand(
            "SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND NOT granted AND database = (SELECT oid FROM pg_database WHERE datname = current_database())", conn);
        return (long)(await cmd.ExecuteScalarAsync())! > 0;
    }

    // Control: asked one after the other, the second request is refused, so the instrument can say "no" and the handler's
    // ledger check works. The defect is only the window between its read and its insert.
    [Fact]
    public async Task RecordRefund_AskedTwiceInSequence_RefusesTheSecond()
    {
        var (tenant, order) = await OverSettledOrderAsync();
        var command = new RecordRefundCommand(tenant, ConnectionOwner.Studio(tenant), order.Id, 10000, "returned at the desk", "host-8608");

        async Task AskAsync()
        {
            await using var ctx = new PaymentsDbContext(Options());
            await new RecordRefundHandler(new PaymentRepository(ctx), new OrderRepository(ctx)).HandleAsync(command, CancellationToken.None);
        }

        await AskAsync();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(AskAsync);

        Assert.Contains("payment.", ex.Message);
        Assert.Equal(10000, await RefundedKopecksAsync(order.Id));
    }
}
