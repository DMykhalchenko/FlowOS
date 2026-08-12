using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// #3988 — the sweep against a REAL database, because the thing it must find is an ABSENCE and a fake
// repository cannot represent one. The whole defect is that every existing sweep is a predicate over
// Payments rows (`.Where(p => p.Status == ...)`), so an order with ZERO payment rows matches none of them:
// there is no row for the predicate to be true of, and that emptiness looks exactly like nothing being
// wrong. What has to be exercised is the anti-join itself, in SQL, against real tables.
//
// Measured live 2026-08-12 on the dev DB against a studio with no LiqPay connection: two taps, two
// Requested purchases, two live orders, zero payment rows, every outbox message handled without error.
[Trait("Category", "RequiresContainer")]
public sealed class UnattemptedOrderSweepTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 8, 12, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Ttl = TimeSpan.FromHours(24);

    private readonly TenantId _tenant = TenantId.New();
    private readonly PaymentClientId _client = new(Guid.NewGuid());

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("flowos_unattempted_sweep_test")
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
    public async Task AnOrderThatNeverGotAPaymentRow_IsFoundAndAnnounced()
    {
        await MigrateAsync();

        var stranded = OrderAt(Now - TimeSpan.FromHours(30), "membership-purchase-" + Guid.NewGuid());
        await SeedAsync(stranded);

        var swept = await SweepAsync();

        Assert.Equal(1, swept);

        await using var ctx = new PaymentsDbContext(Options());
        var reloaded = await ctx.Orders.SingleAsync(o => o.Id == stranded.Id);

        Assert.Equal(Now, reloaded.AttemptLapsedAt);

        // It announced; it did NOT void. What an unattempted order means depends on what it is for, and
        // that decision belongs to the subscriber, not to this module.
        Assert.False(reloaded.IsVoided);
    }

    // The control WITHOUT which the assertion above proves nothing: the same sweep must be able to answer
    // "no". An order that HAS a payment row — the ordinary case, a checkout that was reached — is not
    // stranded and must be left alone, or this sweep would announce an abandonment on every live checkout
    // in the platform.
    [Fact]
    public async Task AnOrderWithAPaymentRow_IsNotSwept()
    {
        await MigrateAsync();

        var attempted = OrderAt(Now - TimeSpan.FromHours(30), "membership-purchase-" + Guid.NewGuid());
        await SeedAsync(attempted);

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            ctx.Payments.Add(Payment.Create(
                _tenant, attempted.Id, _client, attempted.CurrentSubjectRef,
                180000, "Безліміт на місяць", SettlementKind.Charge));
            await ctx.SaveChangesAsync();
        }

        Assert.Equal(0, await SweepAsync());

        await using var verify = new PaymentsDbContext(Options());
        Assert.Null((await verify.Orders.SingleAsync(o => o.Id == attempted.Id)).AttemptLapsedAt);
    }

    // Inside the window the client may still be on the provider's page — the payment row appears only when
    // the form is generated, so "no row yet" and "mid-checkout right now" are the same observation.
    // Announcing here would cancel a purchase out from under someone actively paying.
    [Fact]
    public async Task AnOrderStillInsideItsWindow_IsNotSwept()
    {
        await MigrateAsync();
        await SeedAsync(OrderAt(Now - TimeSpan.FromHours(2), "membership-purchase-" + Guid.NewGuid()));

        Assert.Equal(0, await SweepAsync());
    }

    // The marker is what keeps a 15-minute sweep from re-announcing the same order forever.
    [Fact]
    public async Task AnAlreadyAnnouncedOrder_IsNotSweptTwice()
    {
        await MigrateAsync();
        await SeedAsync(OrderAt(Now - TimeSpan.FromHours(30), "membership-purchase-" + Guid.NewGuid()));

        Assert.Equal(1, await SweepAsync());
        Assert.Equal(0, await SweepAsync());
    }

    // A zero-amount order is a deliberate tombstone (#3656) — it exists so a later caller cannot invent a
    // debt against it, and it will NEVER have a settlement row because there is nothing to settle.
    // Sweeping it would announce an abandonment on an order working exactly as designed.
    [Fact]
    public async Task AZeroAmountTombstoneOrder_IsNotSwept()
    {
        await MigrateAsync();
        await SeedAsync(OrderAt(Now - TimeSpan.FromHours(30), "booking-" + Guid.NewGuid(), amountDueKopecks: 0));

        Assert.Equal(0, await SweepAsync());
    }

    // An order already taken off the books has nothing left to abandon.
    [Fact]
    public async Task AVoidedOrder_IsNotSwept()
    {
        await MigrateAsync();

        var voided = OrderAt(Now - TimeSpan.FromHours(30), "membership-purchase-" + Guid.NewGuid());
        voided.Void([], "booking.cancelled", Now - TimeSpan.FromHours(29));
        await SeedAsync(voided);

        Assert.Equal(0, await SweepAsync());
    }

    private async Task MigrateAsync()
    {
        await using var ctx = new PaymentsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    private Order OrderAt(DateTimeOffset createdAt, string subjectRef, long amountDueKopecks = 180000) =>
        Order.Create(_tenant, _client, subjectRef, amountDueKopecks, "Безліміт на місяць", createdAt);

    private async Task SeedAsync(Order order)
    {
        await using var ctx = new PaymentsDbContext(Options());
        ctx.Orders.Add(order);
        await ctx.SaveChangesAsync();
    }

    private async Task<int> SweepAsync()
    {
        await using var ctx = new PaymentsDbContext(Options());
        var handler = new LapseUnattemptedOrdersHandler(new OrderRepository(ctx));
        return await handler.HandleAsync(new LapseUnattemptedOrdersCommand(Now, Ttl), CancellationToken.None);
    }
}
