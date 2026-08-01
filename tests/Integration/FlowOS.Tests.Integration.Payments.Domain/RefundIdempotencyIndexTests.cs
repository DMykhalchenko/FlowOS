using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// DEC-069-A (#3419) ruling #4 — the DB-level idempotency guard is the authoritative one; the app-layer
// check in SettleRefundHandler has a TOCTOU window a real Postgres constraint is needed to close. Against
// a real database, because an in-memory fake cannot tell you whether a unique index actually exists.
[Trait("Category", "RequiresContainer")]
public sealed class RefundIdempotencyIndexTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("flowos_refund_idempotency_test")
        .WithUsername("test")
        .WithPassword("test")
        .Build();

    public Task InitializeAsync() => _postgres.StartAsync();
    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options;

    [Fact]
    public async Task ASecondPendingRefundAttempt_AgainstTheSameOrder_ViolatesTheUniqueIndex()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant = TenantId.New();
        var client = new PaymentClientId(Guid.NewGuid());
        OrderId orderId;
        Payment original;

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var order = Order.Create(tenant, client, "booking-1", 10000, "Хатха-йога", DateTimeOffset.UtcNow);
            ctx.Orders.Add(order);
            original = Payment.Create(tenant, order.Id, client, "order-1", 10000, "Хатха-йога",
                provider: PaymentProvider.LiqPay);
            original.MarkCompleted("{}", DateTimeOffset.UtcNow);
            original.MarkRefundOwed("booking.cancelled", DateTimeOffset.UtcNow);
            ctx.Payments.Add(original);
            await ctx.SaveChangesAsync();
            orderId = order.Id;
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var first = Payment.CreateRefundAttempt(tenant, orderId, original, 10000, "order-1:refund:a", "host_settled", DateTimeOffset.UtcNow);
            ctx.Payments.Add(first);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var second = Payment.CreateRefundAttempt(tenant, orderId, original, 10000, "order-1:refund:b", "host_settled", DateTimeOffset.UtcNow);
            ctx.Payments.Add(second);

            var ex = await Assert.ThrowsAsync<DbUpdateException>(() => ctx.SaveChangesAsync());
            Assert.IsType<PostgresException>(ex.InnerException);
            Assert.Equal("uq_payments_pending_refund", ((PostgresException)ex.InnerException!).ConstraintName);
        }
    }

    [Fact]
    public async Task ASecondRefundAttempt_IsAllowed_OnceTheFirstIsNoLongerPending()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant = TenantId.New();
        var client = new PaymentClientId(Guid.NewGuid());
        OrderId orderId;
        Payment original;

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var order = Order.Create(tenant, client, "booking-2", 10000, "Хатха-йога", DateTimeOffset.UtcNow);
            ctx.Orders.Add(order);
            original = Payment.Create(tenant, order.Id, client, "order-2", 10000, "Хатха-йога",
                provider: PaymentProvider.LiqPay);
            original.MarkCompleted("{}", DateTimeOffset.UtcNow);
            original.MarkRefundOwed("booking.cancelled", DateTimeOffset.UtcNow);
            ctx.Payments.Add(original);
            await ctx.SaveChangesAsync();
            orderId = order.Id;
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var first = Payment.CreateRefundAttempt(tenant, orderId, original, 10000, "order-2:refund:a", "host_settled", DateTimeOffset.UtcNow);
            first.MarkRefundRejected("insufficient_funds", DateTimeOffset.UtcNow);
            ctx.Payments.Add(first);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var second = Payment.CreateRefundAttempt(tenant, orderId, original, 10000, "order-2:refund:b", "host_settled", DateTimeOffset.UtcNow);
            ctx.Payments.Add(second);
            await ctx.SaveChangesAsync(); // must not throw — the first attempt is RefundFailed, not Pending
        }
    }
}
