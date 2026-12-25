// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// DEC-430 (#12087) — the first writer of a WriteOff row: against Postgres, the remainder of a part-paid order is written off as one accepted row,
// the order leaves the studio's debt list, and a second press finds nothing owed.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class WriteOffRemainderPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_write_off_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new PaymentsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task APartPaidOrder_IsWrittenOff_AndLeavesTheDebtList()
    {
        var studio = TenantId.New();
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var order = Order.Create(studio, ConnectionOwner.Studio(studio), client, "booking-12087", 50000, "Хатха-йога", T0);
        var cash = Payment.Create(studio, order.Id, client, "booking-12087", 30000, "Хатха-йога", SettlementKind.Cash);
        cash.Accept("cash", T0);

        await using (var seed = new PaymentsDbContext(Options()))
        {
            seed.Orders.Add(order);
            seed.Payments.Add(cash);
            await seed.SaveChangesAsync();
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            await new WriteOffRemainderHandler(new OrderRepository(ctx), new PaymentRepository(ctx), TimeProvider.System)
                .HandleAsync(new WriteOffRemainderCommand(studio, ConnectionOwner.Studio(studio), order.Id), CancellationToken.None);
        }

        await using (var read = new PaymentsDbContext(Options()))
        {
            var rows = await read.Payments.Where(p => p.OrderId == order.Id).ToListAsync();
            var writeOff = Assert.Single(rows, p => p.Kind == SettlementKind.WriteOff);
            Assert.Equal(20000, writeOff.AmountKopecks);
            Assert.Equal(PaymentStatus.Accepted, writeOff.Status);
            Assert.Equal("booking-12087:desk:1", writeOff.ProviderOrderRef);

            var debts = await new GetOutstandingOrdersInWindowQueryHandler(new OrderRepository(read), new PaymentRepository(read))
                .HandleAsync(new GetOutstandingOrdersInWindowQuery(studio, T0.AddDays(-1), T0.AddDays(1)), CancellationToken.None);
            Assert.Empty(debts);
        }

        await using var again = new PaymentsDbContext(Options());
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new WriteOffRemainderHandler(new OrderRepository(again), new PaymentRepository(again), TimeProvider.System)
                .HandleAsync(new WriteOffRemainderCommand(studio, ConnectionOwner.Studio(studio), order.Id), CancellationToken.None));
        Assert.Equal("payment.order_already_settled", ex.Message);
    }
}
