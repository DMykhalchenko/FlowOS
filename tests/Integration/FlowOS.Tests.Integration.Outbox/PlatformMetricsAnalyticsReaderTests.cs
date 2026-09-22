using FlowOS.BuildingBlocks.Infrastructure.Analytics;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>#5990's first reader of either rollup table, against real Postgres — the window boundary and
/// the outcome grouping are exactly the kind of thing an in-memory approximation would translate wrong.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class PlatformMetricsAnalyticsReaderTests : IClassFixture<OutboxFixture>
{
    private const string SignupEvent = "FlowOS.Modules.Practitioner.Domain.Events.PractitionerProfileCreated";

    private readonly OutboxFixture _db;

    public PlatformMetricsAnalyticsReaderTests(OutboxFixture db) => _db = db;

    private AnalyticsDbContext Analytics() => new(new DbContextOptionsBuilder<AnalyticsDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    // IClassFixture shares ONE database across every test method in THIS class, and the cursor is a
    // singleton row (Id == AnalyticsCursor.SingletonId) — a second test Adding a fresh AtZero() would
    // collide on that PK. Get-or-create instead, same shape AnalyticsProjector.ProjectAsync itself uses.
    // The never-projected case (no cursor row at all) is deliberately its OWN test class below, with its
    // own fixture instance and so its own database — sharing this one would make it order-dependent.
    private static async Task StampCursorAsync(AnalyticsDbContext db, DateTimeOffset now)
    {
        var cursor = await db.Cursors.SingleOrDefaultAsync(c => c.Id == AnalyticsCursor.SingletonId);
        if (cursor is null)
        {
            cursor = AnalyticsCursor.AtZero();
            db.Cursors.Add(cursor);
        }

        cursor.AdvanceTo(cursor.LastProcessedSequence + 1, now);
    }

    [Fact]
    public async Task SumsSignupsInsideTheWindow_AndExcludesOutsideIt_AndOtherEventTypes()
    {
        var now = DateTimeOffset.UtcNow;
        await using (var db = Analytics())
        {
            await StampCursorAsync(db, now);
            db.EventRollups.Add(EventRollup.Create(null, SignupEvent, AnalyticsTimeBucket.Hourly(now.AddDays(-3)), 5));
            db.EventRollups.Add(EventRollup.Create(null, SignupEvent, AnalyticsTimeBucket.Hourly(now.AddDays(-10)), 2));
            db.EventRollups.Add(EventRollup.Create(null, SignupEvent, AnalyticsTimeBucket.Hourly(now.AddDays(-40)), 100)); // outside the window
            db.EventRollups.Add(EventRollup.Create(null, "FlowOS.Modules.Practitioner.Domain.Events.HostFacetActivated", AnalyticsTimeBucket.Hourly(now.AddDays(-1)), 9)); // different event
            await db.SaveChangesAsync();
        }

        var reading = await new PlatformMetricsAnalyticsReader(Analytics())
            .ReadAsync(now.AddDays(-30), now, SignupEvent, default);

        Assert.NotNull(reading.ProjectionUpdatedAtUtc);
        Assert.Equal(7, reading.Signups);
    }

    [Fact]
    public async Task SumsTheFunnelOutcomesAcrossProvidersAndTenants_WithinTheWindow()
    {
        var now = DateTimeOffset.UtcNow;
        var bucket = AnalyticsTimeBucket.Hourly(now.AddDays(-1));
        await using (var db = Analytics())
        {
            await StampCursorAsync(db, now);
            db.PaymentFunnelRollups.Add(PaymentFunnelRollup.Create(null, "LiqPay", "Created", bucket, 10));
            db.PaymentFunnelRollups.Add(PaymentFunnelRollup.Create(null, "Monobank", "Created", bucket, 4));
            db.PaymentFunnelRollups.Add(PaymentFunnelRollup.Create(null, "LiqPay", "Completed", bucket, 6));
            db.PaymentFunnelRollups.Add(PaymentFunnelRollup.Create(null, "LiqPay", "Failed", bucket, 2));
            db.PaymentFunnelRollups.Add(PaymentFunnelRollup.Create(null, "LiqPay", "Expired", bucket, 1));
            // An outcome outside the four this page shows must not leak into any of the four counts.
            db.PaymentFunnelRollups.Add(PaymentFunnelRollup.Create(null, "Unknown", "OrderCreated", bucket, 999));
            await db.SaveChangesAsync();
        }

        var reading = await new PlatformMetricsAnalyticsReader(Analytics())
            .ReadAsync(now.AddDays(-30), now, SignupEvent, default);

        Assert.Equal(14, reading.FunnelCreated);
        Assert.Equal(6, reading.FunnelCompleted);
        Assert.Equal(2, reading.FunnelFailed);
        Assert.Equal(1, reading.FunnelExpired);
    }
}

/// <summary>Its own fixture instance, and so its own database — an environment where the projector has
/// literally never run once, which the class above cannot show once anything else has stamped a cursor.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class PlatformMetricsAnalyticsReaderNeverProjectedTests(OutboxFixture db) : IClassFixture<OutboxFixture>
{
    private const string SignupEvent = "FlowOS.Modules.Practitioner.Domain.Events.PractitionerProfileCreated";

    [Fact]
    public async Task NoCursorRow_ReadsAsNeverProjected_WithZeroCounts()
    {
        var analytics = new AnalyticsDbContext(new DbContextOptionsBuilder<AnalyticsDbContext>()
            .UseNpgsql(db.ConnectionString).Options);

        var reading = await new PlatformMetricsAnalyticsReader(analytics)
            .ReadAsync(DateTimeOffset.UtcNow.AddDays(-30), DateTimeOffset.UtcNow, SignupEvent, default);

        Assert.Null(reading.ProjectionUpdatedAtUtc);
        Assert.Equal(0, reading.Signups);
        Assert.Equal(0, reading.FunnelCreated);
    }
}
