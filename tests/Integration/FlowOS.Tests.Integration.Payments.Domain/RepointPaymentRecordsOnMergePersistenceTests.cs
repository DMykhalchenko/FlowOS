using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// #6093, DEC-137 §4/§6 — the merge step against a REAL database, for the same reason
// OrderRepointPersistenceTests exists: a fake's SaveChanges cannot prove the repoint was ever WRITTEN,
// and this step's whole point is that a later request — reading the SURVIVOR's payment history from a
// fresh context — sees the retired account's orders and settlements as its own.
//
// PlatformActorId is tenant-less (DEC-011 (only its InstructorAssignment part is DEC-031's)), so the fixture spans TWO tenants deliberately: the merge
// handler's own query (IOrderRepository/IPaymentRepository.GetByClientAsync) is platform-wide by
// construction, and a single-tenant fixture could not distinguish "reached every tenant" from
// "reached the only tenant that exists".
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class RepointPaymentRecordsOnMergePersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_merge_repoint_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    [Fact]
    public async Task Merge_RepointsOrdersAndPaymentsAcrossEveryTenant_AndLeavesAmountsAndTimestampsIntact()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var survivorAccountId = Guid.NewGuid();
        var retiredAccountId = Guid.NewGuid();
        var retiredClient = PaymentClientId.ForPlatformActor(PlatformActorId.From(retiredAccountId));

        var tenantA = TenantId.New();
        var tenantB = TenantId.New();
        Guid orderAId, orderBId, paymentAId;
        long amountKopecks = 30000;
        DateTimeOffset paymentCreatedAt;

        // A settled payment in tenant A, and a bare (unattempted) order in tenant B — both billed under
        // the retired actor's PaymentClientId, the way a self-serve checkout writes it
        // (PaymentPayerResolver.ResolveFromActorAsync).
        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var orderA = Order.Create(tenantA, ConnectionOwner.Studio(tenantA), retiredClient, "booking-a", amountKopecks, "Хатха-йога", DateTimeOffset.UtcNow);
            ctx.Orders.Add(orderA);
            var payment = Payment.Create(tenantA, orderA.Id, retiredClient, "booking-a", amountKopecks, "Хатха-йога");
            payment.MarkCompleted("{}", DateTimeOffset.UtcNow);
            ctx.Payments.Add(payment);

            var orderB = Order.Create(tenantB, ConnectionOwner.Studio(tenantB), retiredClient, "booking-b", 15000, "Аштанга-йога", DateTimeOffset.UtcNow);
            ctx.Orders.Add(orderB);

            await ctx.SaveChangesAsync();
            orderAId = orderA.Id.Value;
            orderBId = orderB.Id.Value;
            paymentAId = payment.Id.Value;
        }

        // Read back the AS-PERSISTED timestamp (Postgres truncates to microsecond precision, one tick
        // narrower than .NET's own DateTimeOffset) rather than the pre-save in-memory value, or this
        // assertion would fail on the round-trip's own rounding before the merge even runs.
        await using (var ctx = new PaymentsDbContext(Options()))
            paymentCreatedAt = (await new PaymentRepository(ctx).FindAsync(new PaymentId(paymentAId), tenantA, CancellationToken.None))!.CreatedAt;

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            await new RepointPaymentRecordsOnMergeHandler(new OrderRepository(ctx), new PaymentRepository(ctx))
                .HandleAsync(new RepointPaymentRecordsOnMergeCommand(survivorAccountId, retiredAccountId), CancellationToken.None);
        }

        // A FRESH context: nothing below can be served by a tracked in-memory instance.
        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var orders = new OrderRepository(ctx);
            var payments = new PaymentRepository(ctx);
            var survivorClient = PaymentClientId.ForPlatformActor(PlatformActorId.From(survivorAccountId));

            var byClient = await orders.GetByClientAsync(survivorClient, CancellationToken.None);
            Assert.Equal(2, byClient.Count);
            Assert.Contains(byClient, o => o.Id == new OrderId(orderAId) && o.TenantId == tenantA);
            Assert.Contains(byClient, o => o.Id == new OrderId(orderBId) && o.TenantId == tenantB);

            // Nothing left under the retired actor.
            Assert.Empty(await orders.GetByClientAsync(retiredClient, CancellationToken.None));

            var settlements = await payments.GetByClientAsync(survivorClient, CancellationToken.None);
            var settlement = Assert.Single(settlements);
            Assert.Equal(paymentAId, settlement.Id.Value);
            // Amount and timestamp untouched — the merge step re-points the payer reference only.
            Assert.Equal(amountKopecks, settlement.AmountKopecks);
            Assert.Equal(paymentCreatedAt, settlement.CreatedAt);
            Assert.Equal(PaymentStatus.Completed, settlement.Status);
        }
    }

    [Fact]
    public async Task Merge_RunTwice_IsIdempotent()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var survivorAccountId = Guid.NewGuid();
        var retiredAccountId = Guid.NewGuid();
        var retiredClient = PaymentClientId.ForPlatformActor(PlatformActorId.From(retiredAccountId));
        var tenant = TenantId.New();

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var order = Order.Create(tenant, ConnectionOwner.Studio(tenant), retiredClient, "booking-a", 10000, "class", DateTimeOffset.UtcNow);
            ctx.Orders.Add(order);
            await ctx.SaveChangesAsync();
        }

        var command = new RepointPaymentRecordsOnMergeCommand(survivorAccountId, retiredAccountId);
        await using (var ctx = new PaymentsDbContext(Options()))
            await new RepointPaymentRecordsOnMergeHandler(new OrderRepository(ctx), new PaymentRepository(ctx))
                .HandleAsync(command, CancellationToken.None);

        // A redelivery of PlatformAccountsMerged (at-least-once, ADR-0015) finds nothing left under the
        // retired actor's ClientId and must no-op rather than throw or duplicate anything.
        await using (var ctx = new PaymentsDbContext(Options()))
            await new RepointPaymentRecordsOnMergeHandler(new OrderRepository(ctx), new PaymentRepository(ctx))
                .HandleAsync(command, CancellationToken.None);

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var survivorClient = PaymentClientId.ForPlatformActor(PlatformActorId.From(survivorAccountId));
            var byClient = await new OrderRepository(ctx).GetByClientAsync(survivorClient, CancellationToken.None);
            Assert.Single(byClient);
        }
    }
}
