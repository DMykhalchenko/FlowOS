// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// #8074 (DEC-455) — what only the database can settle: one coupon per grant, one order per coupon, one tenant per read.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class DiscountCouponPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 10, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Studio = TenantId.New();
    private readonly Guid _client = Guid.NewGuid();
    private string _connectionString = "";

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_coupon_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = Context();
        await ctx.Database.MigrateAsync();
        await OutboxSchema.EnsureCreatedAsync(_connectionString);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private PaymentsDbContext Context() => new(new DbContextOptionsBuilder<PaymentsDbContext>()
        .UseNpgsql(_connectionString)
        .AddInterceptors(new DomainEventOutboxInterceptor(TimeProvider.System))
        .Options);

    private async Task<DiscountCoupon> SeedAsync(TenantId tenant, Guid? grant = null)
    {
        await using var ctx = Context();
        var coupon = DiscountCoupon.Issue(tenant, _client, 10, grant ?? Guid.NewGuid(), Now);
        ctx.DiscountCoupons.Add(coupon);
        await ctx.SaveChangesAsync();
        return coupon;
    }

    private async Task<Order> BookAsync(PaymentsDbContext ctx, string subject)
    {
        var orders = new OrderRepository(ctx);
        return await new CouponOrderProvisioner(orders, new OrderProvisioner(orders), new DiscountCouponRepository(ctx), new FixedClock()).EnsureAsync(
            Studio, _client, PaymentClientId.ForCrmClient(_client), subject, 50_000, "Хатха", null, null, CancellationToken.None);
    }

    [Fact]
    public async Task OneGrant_MakesOneCoupon()
    {
        var grant = Guid.NewGuid();
        await SeedAsync(Studio, grant);

        await Assert.ThrowsAsync<DbUpdateException>(() => SeedAsync(Studio, grant));
    }

    [Fact]
    public async Task TheOrderAndTheSpentCoupon_LandInOneSave_AndAReleasedCouponIsFoundAgain()
    {
        await SeedAsync(TenantId.New());
        var coupon = await SeedAsync(Studio);

        OrderId orderId;
        await using (var ctx = Context())
        {
            var order = await BookAsync(ctx, "booking-1");
            await new OrderRepository(ctx).SaveChangesAsync(CancellationToken.None);
            orderId = order.Id;
        }

        await using var after = Context();
        var coupons = new DiscountCouponRepository(after);
        Assert.Equal(45_000, (await after.Orders.SingleAsync()).AmountDueKopecks);
        Assert.Null(await coupons.FindUsableAsync(Studio, _client, Now, CancellationToken.None));
        var spent = await coupons.FindByOrderAsync(Studio, orderId, CancellationToken.None);
        Assert.Equal(coupon.Id, spent!.Id);

        spent.Release(orderId, Now);
        await coupons.SaveChangesAsync(CancellationToken.None);
        Assert.Equal(coupon.Id, (await coupons.FindUsableAsync(Studio, _client, Now, CancellationToken.None))!.Id);
        Assert.Null(await coupons.FindUsableAsync(Studio, _client, Now.AddDays(90), CancellationToken.None));
    }

    [Fact]
    public async Task TwoBookingsAtOnce_CannotBothTakeOneCoupon()
    {
        await SeedAsync(Studio);
        await using var first = Context();
        await using var second = Context();
        await BookAsync(first, "booking-1");
        await BookAsync(second, "booking-2");

        await first.SaveChangesAsync();
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());

        await using var after = Context();
        Assert.Equal(45_000, (await after.Orders.SingleAsync()).AmountDueKopecks);
    }
}
