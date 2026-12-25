using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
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
[Collection(PaymentsPostgresCollection.Name)]
public sealed class UnattemptedOrderSweepTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 8, 12, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Ttl = TimeSpan.FromHours(24);

    // #3991 — what the composition root supplies in production: the one subject kind that has an
    // OrderAbandonedWithoutAttempt subscriber. Written as a literal rather than referenced from
    // MembershipPurchaseOrderId, which lives in the Web layer this module may not see.
    private static readonly string[] AnnouncedPrefixes = ["membership-purchase-"];

    private readonly TenantId _tenant = TenantId.New();
    private readonly PaymentClientId _client = PaymentClientId.ForCrmClient(Guid.NewGuid());

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_unattempted_sweep_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>()
            .UseNpgsql(_connectionString)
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
        // #3991 — an ANNOUNCED subject kind, so the zero amount is the only thing that can be keeping it
        // out. With the booking-shaped ref this test was written with, the subject filter would exclude it
        // too and the test would stay green with the tombstone rule deleted.
        await SeedAsync(OrderAt(
            Now - TimeSpan.FromHours(30), "membership-purchase-" + Guid.NewGuid(), amountDueKopecks: 0));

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

    // #3991 — the sweep announces only subjects something is LISTENING for. A book-then-pay booking with no
    // payment row is not a fault: the seat is real and the studio settles it at the desk, so it crosses this
    // window on merit, and announcing it produced an outbox row every subscriber discarded — one per unpaid
    // booking, forever, plus the whole history on the first tick after deploy.
    //
    // Both subjects in ONE test and one sweep, deliberately: apart, "the booking was not swept" passes for
    // any reason at all, including a filter that selects nothing. The membership order beside it is the
    // control that makes the negative mean something.
    [Fact]
    public async Task ABookingShapedSubject_IsNotAnnouncedWhileAMembershipShapedOneIs()
    {
        await MigrateAsync();

        var booking = OrderAt(Now - TimeSpan.FromHours(30), "booking-" + Guid.NewGuid());
        var purchase = OrderAt(Now - TimeSpan.FromHours(30), "membership-purchase-" + Guid.NewGuid());
        await SeedAsync(booking);
        await SeedAsync(purchase);

        Assert.Equal(1, await SweepAsync());

        await using var ctx = new PaymentsDbContext(Options());
        Assert.Null((await ctx.Orders.SingleAsync(o => o.Id == booking.Id)).AttemptLapsedAt);
        Assert.Equal(Now, (await ctx.Orders.SingleAsync(o => o.Id == purchase.Id)).AttemptLapsedAt);
    }

    // The subject filter reads the CURRENT ref — the last element of the append-only list — because that is
    // the one the announcement will carry. An order repointed off a booking and onto a membership purchase
    // (or the reverse) must be judged by what it stands for now, not by what it once did.
    [Fact]
    public async Task ARepointedOrder_IsJudgedByItsCurrentSubject()
    {
        await MigrateAsync();

        var ontoPurchase = OrderAt(Now - TimeSpan.FromHours(30), "booking-" + Guid.NewGuid());
        ontoPurchase.RepointSubject(
            "membership-purchase-" + Guid.NewGuid(), 180000, "Безліміт на місяць", Now - TimeSpan.FromHours(29));

        var offPurchase = OrderAt(Now - TimeSpan.FromHours(30), "membership-purchase-" + Guid.NewGuid());
        offPurchase.RepointSubject(
            "booking-" + Guid.NewGuid(), 180000, "Ранкова практика", Now - TimeSpan.FromHours(29));

        await SeedAsync(ontoPurchase);
        await SeedAsync(offPurchase);

        Assert.Equal(1, await SweepAsync());

        await using var ctx = new PaymentsDbContext(Options());
        Assert.Equal(Now, (await ctx.Orders.SingleAsync(o => o.Id == ontoPurchase.Id)).AttemptLapsedAt);
        Assert.Null((await ctx.Orders.SingleAsync(o => o.Id == offPurchase.Id)).AttemptLapsedAt);
    }

    private async Task MigrateAsync()
    {
        await using var ctx = new PaymentsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    private Order OrderAt(DateTimeOffset createdAt, string subjectRef, long amountDueKopecks = 180000) =>
        Order.Create(_tenant, ConnectionOwner.Studio(_tenant), _client, subjectRef, amountDueKopecks, "Безліміт на місяць", createdAt);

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
        return await handler.HandleAsync(
            new LapseUnattemptedOrdersCommand(Now, Ttl, AnnouncedPrefixes), CancellationToken.None);
    }
}
