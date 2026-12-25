// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// #6293 — the Teacher facet's «Оплати» read is PAYEE-scoped, cross-tenant by construction (a hoteling
// teacher's orders carry as many TenantId values as studios they've taught at). Against a real
// database, not a fake repository, because ix_orders_payee_created_at and the WHERE clause it serves
// are exactly the kind of thing that can silently fail to exist or silently match the wrong column —
// the same reasoning PaymentProviderConnectionOwnerIsolationTests already applies to ConnectionOwner.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class OrderPayeeIsolationTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"order_payee_isolation_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    [Fact]
    public async Task GetByPayeeInWindow_ReturnsOnlyThisPayeesOrders_AcrossTenants()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var teacher = PlatformActorId.New();
        var payee = ConnectionOwner.Practitioner(teacher);
        var studioA = TenantId.New();
        var studioB = TenantId.New();
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new OrderRepository(ctx);
            // Two studios this teacher hotels at — cross-tenant by construction.
            await repo.AddAsync(Order.Create(studioA, payee, client, "booking-a", 10000, "Клас А", now), CancellationToken.None);
            await repo.AddAsync(Order.Create(studioB, payee, client, "booking-b", 20000, "Клас Б", now), CancellationToken.None);
            // A different payee (the studio itself) at studioA — must not leak into the teacher's read.
            await repo.AddAsync(Order.Create(studioA, ConnectionOwner.Studio(studioA), client, "booking-c", 30000, "Клас В", now), CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new OrderRepository(ctx);
            var result = await repo.GetByPayeeInWindowAsync(payee, now.AddDays(-1), now.AddDays(1), CancellationToken.None);

            Assert.Equal(2, result.Count);
            Assert.All(result, o => Assert.Equal(payee, o.Payee));
            Assert.Contains(result, o => o.TenantId == studioA && o.CurrentSubjectRef == "booking-a");
            Assert.Contains(result, o => o.TenantId == studioB && o.CurrentSubjectRef == "booking-b");
        }
    }

    // The sharpest case, same reasoning as PaymentProviderConnectionOwnerIsolationTests's own version of
    // this test: a TenantId and a PlatformActorId are both Guids sharing one column (payee_id), so a
    // query that filtered on the value alone — ignoring payee_kind — would hand a studio's orders to a
    // practitioner who happens to share its Guid.
    [Fact]
    public async Task AStudioAndAPractitionerSharingAGuid_DoNotSeeEachOthersOrders()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var shared = Guid.NewGuid();
        var studioTenant = new TenantId(shared);
        var studio = ConnectionOwner.Studio(studioTenant);
        var practitioner = ConnectionOwner.Practitioner(PlatformActorId.From(shared));
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;

        Assert.Equal(studio.Id, practitioner.Id);

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new OrderRepository(ctx);
            await repo.AddAsync(Order.Create(studioTenant, studio, client, "studio-order", 10000, "Студія", now), CancellationToken.None);
            await repo.AddAsync(Order.Create(studioTenant, practitioner, client, "practitioner-order", 20000, "Практик", now), CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new OrderRepository(ctx);
            var studioOrders = await repo.GetByPayeeInWindowAsync(studio, now.AddDays(-1), now.AddDays(1), CancellationToken.None);
            var practitionerOrders = await repo.GetByPayeeInWindowAsync(practitioner, now.AddDays(-1), now.AddDays(1), CancellationToken.None);

            Assert.Equal("studio-order", Assert.Single(studioOrders).CurrentSubjectRef);
            Assert.Equal("practitioner-order", Assert.Single(practitionerOrders).CurrentSubjectRef);
        }
    }

    [Fact]
    public async Task GetByPayeeInWindow_ExcludesOrdersOutsideTheWindow()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var payee = ConnectionOwner.Practitioner(PlatformActorId.New());
        var tenant = TenantId.New();
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new OrderRepository(ctx);
            await repo.AddAsync(Order.Create(tenant, payee, client, "in-window", 10000, "В межах", now), CancellationToken.None);
            await repo.AddAsync(Order.Create(tenant, payee, client, "before-window", 10000, "До меж", now.AddDays(-30)), CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new OrderRepository(ctx);
            var result = await repo.GetByPayeeInWindowAsync(payee, now.AddDays(-1), now.AddDays(1), CancellationToken.None);

            Assert.Equal("in-window", Assert.Single(result).CurrentSubjectRef);
        }
    }

    [Fact]
    public async Task GetByPayee_Unbounded_ReturnsEveryOrderRegardlessOfAge()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var payee = ConnectionOwner.Practitioner(PlatformActorId.New());
        var tenant = TenantId.New();
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new OrderRepository(ctx);
            await repo.AddAsync(Order.Create(tenant, payee, client, "recent", 10000, "Нещодавній", now), CancellationToken.None);
            await repo.AddAsync(Order.Create(tenant, payee, client, "old", 10000, "Старий", now.AddYears(-1)), CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new OrderRepository(ctx);
            var result = await repo.GetByPayeeAsync(payee, CancellationToken.None);

            Assert.Equal(2, result.Count);
        }
    }

    // The Payment-side twin of the Order tests above: a Payment row carries only a tenant, so
    // GetByPayeeInWindowAsync joins to the order it settles — this proves the join, not just the
    // handler that calls it.
    [Fact]
    public async Task Payments_GetByPayeeInWindow_JoinsThroughTheOrderAndExcludesOtherPayees()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var payee = ConnectionOwner.Practitioner(PlatformActorId.New());
        var otherPayee = ConnectionOwner.Practitioner(PlatformActorId.New());
        var tenant = TenantId.New();
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;

        Order mine, theirs;

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var orders = new OrderRepository(ctx);
            mine = Order.Create(tenant, payee, client, "mine", 10000, "Моє", now);
            theirs = Order.Create(tenant, otherPayee, client, "theirs", 10000, "Чуже", now);
            await orders.AddAsync(mine, CancellationToken.None);
            await orders.AddAsync(theirs, CancellationToken.None);
            await orders.SaveChangesAsync(CancellationToken.None);

            var payments = new PaymentRepository(ctx);
            await payments.AddAsync(Payment.Create(tenant, mine.Id, client, "ref-mine", 10000, "Моє", SettlementKind.Charge, "Клієнт"), CancellationToken.None);
            await payments.AddAsync(Payment.Create(tenant, theirs.Id, client, "ref-theirs", 10000, "Чуже", SettlementKind.Charge, "Клієнт"), CancellationToken.None);
            await payments.SaveChangesAsync(CancellationToken.None);
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var payments = new PaymentRepository(ctx);
            var result = await payments.GetByPayeeInWindowAsync(payee, now.AddDays(-1), now.AddDays(1), CancellationToken.None);

            Assert.Equal("ref-mine", Assert.Single(result).ProviderOrderRef);
        }
    }
}
