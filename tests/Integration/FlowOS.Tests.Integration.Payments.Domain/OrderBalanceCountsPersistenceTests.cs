// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// #5952 — `OrderRepository.CountOutstandingAsync` restates `SettlementLine.SettledKopecks` **in SQL**,
// because the ring badge cannot afford the existing path (a settlement query per order, in memory). That
// restatement is a SECOND COPY of a domain rule, and the hazard is not that it is wrong today: it is that
// the two can drift apart silently, each looking right on its own.
//
// So this test does not assert numbers it was told. It builds a MATRIX of settlement rows — every
// (kind, status) pair that could plausibly land against an order — and asserts the database's count
// equals what the AGGREGATE itself says about the same rows. A change to either side that the other does
// not follow fails here, which is the only place it can be caught.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class OrderBalanceCountsPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private readonly TenantId _tenant = TenantId.New();
    private string _connectionString = "";

    public async Task InitializeAsync()
    {
        var databaseName = $"pay_order_balance_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new PaymentsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task TheSqlCount_AgreesWithTheAggregate_AcrossEverySettlementShape()
    {
        var payee = ConnectionOwner.Studio(_tenant);
        var orders = new List<Order>();
        var settlements = new List<Payment>();

        // One order per settlement shape, so each row's effect is isolated and a disagreement names the
        // shape that caused it rather than a sum that no longer adds up.
        foreach (var (label, shape) in Shapes())
        {
            var order = Order.Create(_tenant, payee, Client(), $"subject:{label}", 50_000, "Хатха-йога", DateTimeOffset.UtcNow);
            orders.Add(order);
            settlements.AddRange(shape(order));
        }

        // An order nobody ever touched: the plain debt, and the control that proves the join is a LEFT one
        // — an inner join would drop it and the count would silently under-report every unattempted order.
        orders.Add(Order.Create(_tenant, payee, Client(), "subject:untouched", 50_000, "Хатха-йога", DateTimeOffset.UtcNow));

        // A voided order with a real amount: the aggregate reads its balance as zero whatever it owes.
        var voided = Order.Create(_tenant, payee, Client(), "subject:voided", 50_000, "Хатха-йога", DateTimeOffset.UtcNow);
        voided.Void([], "order.cancelled", DateTimeOffset.UtcNow);
        orders.Add(voided);

        // Another studio's order, unpaid — nothing about it may reach this tenant's number.
        var foreign = TenantId.New();
        var foreignOrder = Order.Create(foreign, ConnectionOwner.Studio(foreign), Client(), "subject:foreign", 50_000, "Хатха-йога", DateTimeOffset.UtcNow);

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            ctx.Orders.AddRange(orders);
            ctx.Orders.Add(foreignOrder);
            ctx.Payments.AddRange(settlements);
            await ctx.SaveChangesAsync();
        }

        // What the DOMAIN says about exactly these rows — computed here, never hard-coded, so this side
        // moves with the aggregate rather than with my expectations of it.
        var expectedDebts = 0;
        var expectedCredits = 0;
        foreach (var order in orders)
        {
            var lines = settlements.Where(p => p.OrderId == order.Id).ToList();
            var outstanding = order.OutstandingKopecks(lines.Select(SettlementLine.From));
            var inFlight = lines.Any(p => p.Status == PaymentStatus.Pending
                && p.Kind is SettlementKind.Charge or SettlementKind.Cash
                          or SettlementKind.Comp or SettlementKind.WriteOff);

            if (outstanding > 0 && !inFlight) expectedDebts++;
            if (outstanding < 0) expectedCredits++;
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var counts = await new OrderRepository(ctx).CountOutstandingAsync(_tenant, CancellationToken.None);

            Assert.Equal(expectedDebts, counts.Outstanding);
            Assert.Equal(expectedCredits, counts.OverSettled);

            // The instrument has to be able to say something other than zero, in both directions — a
            // count that answered 0 for everything would satisfy an equality against a mis-derived
            // expectation just as happily.
            Assert.True(counts.Outstanding > 0, "the matrix must contain at least one real debt");
            Assert.True(counts.OverSettled > 0, "the matrix must contain at least one real credit");

            // And nothing of this tenant's reaches the neighbour's ledger.
            var theirs = await new OrderRepository(ctx).CountOutstandingAsync(foreign, CancellationToken.None);
            Assert.Equal(1, theirs.Outstanding);
            Assert.Equal(0, theirs.OverSettled);
        }
    }

    // Every settlement shape that can sit against an order, named by what it is. The expectations are
    // NOT written here — both sides of the assertion derive from these rows.
    private IEnumerable<(string Label, Func<Order, IEnumerable<Payment>> Rows)> Shapes()
    {
        yield return ("pending-charge", o => [Row(o, SettlementKind.Charge, p => { })]);
        yield return ("failed-charge", o => [Row(o, SettlementKind.Charge, p => p.MarkFailed("declined", "{}", Now))]);
        yield return ("expired-charge", o => [Row(o, SettlementKind.Charge, p => p.Expire(Now))]);
        yield return ("completed-charge", o => [Row(o, SettlementKind.Charge, p => p.MarkCompleted("{}", Now))]);
        yield return ("accepted-cash", o => [Row(o, SettlementKind.Cash, p => p.Accept("cash", Now))]);
        yield return ("refund-owed-charge", o => [Row(o, SettlementKind.Charge, p =>
        {
            p.MarkCompleted("{}", Now);
            p.MarkRefundOwed(RefundOwedReason.BookingCancelled, Now);
        })]);
        yield return ("over-settled-twice", o => [
            Row(o, SettlementKind.Charge, p => p.MarkCompleted("{}", Now)),
            Row(o, SettlementKind.Cash, p => p.Accept("cash", Now)),
        ]);
        yield return ("partly-settled", o => [Row(o, SettlementKind.Cash, p => p.Accept("cash", Now), kopecks: 20_000)]);
    }

    private Payment Row(Order order, SettlementKind kind, Action<Payment> settle, long? kopecks = null)
    {
        var payment = Payment.Create(
            _tenant, order.Id, order.ClientId, $"ref-{Guid.NewGuid():N}",
            kopecks ?? order.AmountDueKopecks, "Хатха-йога", kind);
        settle(payment);
        return payment;
    }

    private static DateTimeOffset Now => DateTimeOffset.UtcNow;

    private static PaymentClientId Client() => PaymentClientId.ForCrmClient(Guid.NewGuid());
}
