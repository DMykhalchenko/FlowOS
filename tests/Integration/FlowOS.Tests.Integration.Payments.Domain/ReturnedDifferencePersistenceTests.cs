// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// #12298 — the difference of a move to a cheaper class goes back and the charge stays paid. Against a real database, because two rows change in one save: the charge returns from
// RefundOwed and the returned part is a new Refund row; either one missing leaves the order reading as unpaid, or as still holding the money.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class ReturnedDifferencePersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_returned_difference_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private PaymentsDbContext Context() => new(new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(_connectionString).Options);

    [Fact]
    public async Task AnAttestedDifference_LeavesTheChargeAccepted_AndTheOrderSettledAtTheNewPrice()
    {
        var tenant = TenantId.New();
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var order = Order.Create(tenant, ConnectionOwner.Studio(tenant), client, "booking-a", 40_000, "class", Now);
        var charge = Payment.Create(tenant, order.Id, client, "booking-a", 40_000, "class", SettlementKind.Cash);
        charge.Accept("cash", Now);
        order.RepointSubject("booking-b", 25_000, "class", Now);
        charge.MarkRefundOwed(RefundOwedReason.TransferDifference, Now, 15_000);

        await using (var ctx = Context())
        {
            await ctx.Database.MigrateAsync();
            ctx.Orders.Add(order);
            ctx.Payments.Add(charge);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = Context())
        {
            await new RefundPaymentHandler(new PaymentRepository(ctx), new OrderRepository(ctx)).HandleAsync(
                new RefundPaymentCommand(tenant, order.Payee, charge.Id, "host_settled", "host-1", "cash"), CancellationToken.None);
        }

        await using (var ctx = Context())
        {
            var rows = await new PaymentRepository(ctx).GetByOrderAsync(order.Id, tenant, CancellationToken.None);
            var stored = await ctx.Orders.SingleAsync(o => o.Id == order.Id);

            Assert.Equal(PaymentStatus.Accepted, rows.Single(p => p.Id == charge.Id).Status);
            var returned = Assert.Single(rows, p => p.Kind is SettlementKind.Refund);
            Assert.Equal(15_000, returned.AmountKopecks);
            Assert.Equal(PaymentStatus.Completed, returned.Status);
            Assert.Equal(0, stored.OutstandingKopecks(rows.Select(SettlementLine.From)));
        }
    }

    // Two cheaper moves before anything went back: the second one reads the first one's figure from the database and raises it, with no credit row beside it.
    [Fact]
    public async Task ASecondCheaperMove_RaisesTheStoredFigure_AndWritesNoCredit()
    {
        var tenant = TenantId.New();
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var order = Order.Create(tenant, ConnectionOwner.Studio(tenant), client, "booking-a", 40_000, "class", Now);
        var charge = Payment.Create(tenant, order.Id, client, "booking-a", 40_000, "class", SettlementKind.Cash);
        charge.Accept("cash", Now);

        await using (var ctx = Context())
        {
            await ctx.Database.MigrateAsync();
            ctx.Orders.Add(order);
            ctx.Payments.Add(charge);
            await ctx.SaveChangesAsync();
        }

        foreach (var (from, to, price) in new[] { ("booking-a", "booking-b", 30_000L), ("booking-b", "booking-c", 25_000L) })
        {
            await using var ctx = Context();
            await new RepointOrderSubjectHandler(new OrderRepository(ctx), new PaymentRepository(ctx), new DiscountCouponRepository(ctx)).HandleAsync(
                new RepointOrderSubjectCommand(tenant, from, to, price, "class"), CancellationToken.None);
        }

        await using (var ctx = Context())
        {
            var rows = await new PaymentRepository(ctx).GetByOrderAsync(order.Id, tenant, CancellationToken.None);
            var stored = Assert.Single(rows);
            Assert.Equal(PaymentStatus.RefundOwed, stored.Status);
            Assert.Equal(15_000, stored.RefundOwedKopecks);
        }
    }
}
