// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Tests.TestKit;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// #9172 — OrderProvisioner.EnsureAsync was find-then-insert with nothing between the two, and payments.orders has no key on the subject: a guest
// paying straight after booking (the invoice) and the outbox's OrderOnBookingConfirmedHandler each found no order and each inserted one — four
// bookings on prod, 3–200 ms apart. Each attempt here has its own context, as two requests do, and the attempts are released together and repeated:
// a race that happens to be won once proves nothing.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class OrderProvisionRaceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly TenantId Tenant = TenantId.New();
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_provision_{Guid.NewGuid():N}";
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

    private static Task<Order> EnsureAsync(OrderRepository orders, string subject) =>
        new OrderProvisioner(orders).EnsureAsync(
            Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(Guid.NewGuid()), subject, 50000, "Хатха", CancellationToken.None);

    private async Task<int> OrdersForAsync(string subject)
    {
        await using var reader = new PaymentsDbContext(Options());
        return await reader.Orders.CountAsync(o => EF.Property<List<string>>(o, "_subjectRefs").Contains(subject));
    }

    // The prod shape: one side saves through IOrderRepository (the outbox handler), the other adds a payment and saves through
    // IPaymentRepository (the invoice). Both sides are represented, so the lock is proven committed by EITHER repository's save.
    [Fact]
    public async Task ConcurrentProvisionsOfOneSubject_LeaveOneOrder_AndThePaymentOnIt()
    {
        const int Attempts = 6;

        for (var round = 0; round < 3; round++)
        {
            var subject = $"booking-{Guid.NewGuid()}";
            using var gate = new ManualResetEventSlim(false);
            // A dedicated thread per attempt: on the pool, attempts scheduled after gate.Set() would start late and race nothing.
            var tasks = Enumerable.Range(0, Attempts).Select(i => Task.Factory.StartNew(async () =>
            {
                gate.Wait();
                await using var ctx = new PaymentsDbContext(Options());
                var orders = new OrderRepository(ctx);
                var order = await EnsureAsync(orders, subject);
                if (i % 2 == 0)
                {
                    await orders.SaveChangesAsync(CancellationToken.None);
                    return (OrderId?)null;
                }

                var payments = new PaymentRepository(ctx);
                var payment = Payment.Create(Tenant, order.Id, PaymentClientId.ForCrmClient(Guid.NewGuid()), $"{subject}:{i}", 50000, "Хатха",
                    provider: PaymentProvider.Monobank);
                await payments.AddAsync(payment, CancellationToken.None);
                Assert.True(await payments.TrySaveChangesAsync(payment, CancellationToken.None));
                return (OrderId?)order.Id;
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap()).ToList();

            gate.Set();
            var paidOn = (await Task.WhenAll(tasks)).OfType<OrderId>().Distinct().ToList();

            Assert.Equal(1, await OrdersForAsync(subject));
            var only = Assert.Single(paidOn);
            await using var reader = new PaymentsDbContext(Options());
            Assert.Equal(Attempts / 2, await reader.Payments.CountAsync(p => p.OrderId == only));
        }
    }

    // The trap the lock had to avoid: the transaction it opens must be committed by the save that ends the unit of work, and the invoice's save
    // goes through IPaymentRepository. Before #9172 only OrderRepository committed it, so this order and payment were rolled back at dispose.
    [Fact]
    public async Task AProvisionSavedThroughThePaymentRepository_IsCommitted()
    {
        var subject = $"booking-{Guid.NewGuid()}";
        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var order = await EnsureAsync(new OrderRepository(ctx), subject);
            var payments = new PaymentRepository(ctx);
            var payment = Payment.Create(Tenant, order.Id, PaymentClientId.ForCrmClient(Guid.NewGuid()), subject, 50000, "Хатха",
                provider: PaymentProvider.Monobank);
            await payments.AddAsync(payment, CancellationToken.None);
            Assert.True(await payments.TrySaveChangesAsync(payment, CancellationToken.None));
        }

        Assert.Equal(1, await OrdersForAsync(subject));
        await using var reader = new PaymentsDbContext(Options());
        Assert.Equal(1, await reader.Payments.CountAsync(p => p.ProviderOrderRef == subject));
    }

    // An outbox drain batch shares one scope across messages: a handler that locks and then fails abandons its unit, so the next unit of work on
    // the same context neither waits on the lock nor rides in its transaction, and the abandoned order is not written by the next save — the
    // other connection's order stays the only one for that subject.
    [Fact]
    public async Task ALockReleasedAfterAFailure_LeavesTheContextUsableForTheNextUnitOfWork()
    {
        var abandoned = $"booking-{Guid.NewGuid()}";
        var next = $"booking-{Guid.NewGuid()}";
        await using var ctx = new PaymentsDbContext(Options());
        var orders = new OrderRepository(ctx);

        await EnsureAsync(orders, abandoned);
        await orders.AbandonUnitOfWorkAsync();

        await using (var other = new PaymentsDbContext(Options()))
        {
            var otherOrders = new OrderRepository(other);
            await EnsureAsync(otherOrders, abandoned).WaitAsync(TimeSpan.FromSeconds(10));
            await otherOrders.SaveChangesAsync(CancellationToken.None);
        }

        await EnsureAsync(orders, next);
        await orders.SaveChangesAsync(CancellationToken.None);

        Assert.Equal(1, await OrdersForAsync(abandoned));
        Assert.Equal(1, await OrdersForAsync(next));
    }
}
