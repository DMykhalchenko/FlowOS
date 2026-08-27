using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Analytics;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #4149 — the projection worker's testable core. Written against AnalyticsProjector rather than the
// BackgroundService that ticks it, same reasoning as OutboxDrainerTests: a worker only observable by
// waiting for a timer is a worker nobody actually asserts.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class AnalyticsProjectorTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public AnalyticsProjectorTests(OutboxFixture db) => _db = db;

    private const string SomeEvent = "FlowOS.Modules.Test.Events.SomeEvent";
    private const string OtherEvent = "FlowOS.Modules.Test.Events.OtherEvent";
    private const string PaymentCompleted = "FlowOS.Modules.Payments.Domain.Events.PaymentCompleted";
    private const string MonobankPaymentFailed = "FlowOS.Modules.Payments.Domain.Events.MonobankPaymentFailed";

    private OutboxDbContext Log() => new(new DbContextOptionsBuilder<OutboxDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private AnalyticsDbContext Analytics() => new(new DbContextOptionsBuilder<AnalyticsDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private static AnalyticsProjector Projector(
        AnalyticsDbContext db, params IAnalyticsDimensionExtractor[] extractors) =>
        new(db, extractors.Length == 0 ? [new TestFunnelExtractor()] : extractors,
            TimeProvider.System, NullLogger<AnalyticsProjector>.Instance);

    private async Task SeedAsync(TenantId? tenant, string eventType, DateTimeOffset occurredAtUtc, string payload = "{}")
    {
        await using var log = Log();
        log.Messages.Add(OutboxMessage.For(tenant, eventType, payload, occurredAtUtc));
        await log.SaveChangesAsync();
    }

    // #4634 — a small local double standing in for the real PaymentsFunnelDimensionExtractor, which now
    // lives in the Payments module next to the events it classifies (this project tests the generic
    // AnalyticsProjector, not Payments-specific funnel logic, and must not depend on that module).
    // Recognizes exactly the two event types the tests below seed.
    private sealed class TestFunnelExtractor : IAnalyticsDimensionExtractor
    {
        public bool TryExtract(OutboxMessage message, out string provider, out string outcome)
        {
            (provider, outcome) = message.EventType switch
            {
                PaymentCompleted => ("LiqPay", "Completed"),
                MonobankPaymentFailed => ("Monobank", "Failed"),
                _ => (string.Empty, string.Empty),
            };

            return provider.Length > 0;
        }
    }

    // A test double standing in for a future payload-reading extractor: it recognizes the marker event
    // type and then throws, simulating malformed JSON in Payload. The projector must swallow it.
    private sealed class ThrowingExtractor : IAnalyticsDimensionExtractor
    {
        public bool TryExtract(OutboxMessage message, out string provider, out string outcome)
        {
            if (message.EventType == SomeEvent)
            {
                throw new FormatException("malformed payload");
            }

            provider = string.Empty;
            outcome = string.Empty;
            return false;
        }
    }

    [Fact]
    public async Task EveryEventType_IsCountedGenerically_RegardlessOfSubscriber()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var hour = new DateTimeOffset(2026, 8, 18, 10, 0, 0, TimeSpan.Zero);

        await SeedAsync(tenant, SomeEvent, hour.AddMinutes(5));
        await SeedAsync(tenant, SomeEvent, hour.AddMinutes(40));
        await SeedAsync(tenant, OtherEvent, hour.AddMinutes(10));

        await using var db = Analytics();
        await Projector(db).ProjectAsync(500, CancellationToken.None);

        var someEventRollup = await db.EventRollups.SingleAsync(r =>
            r.TenantId == tenant && r.EventType == SomeEvent && r.BucketStartUtc == hour);
        var otherEventRollup = await db.EventRollups.SingleAsync(r =>
            r.TenantId == tenant && r.EventType == OtherEvent && r.BucketStartUtc == hour);

        Assert.Equal(2, someEventRollup.Count);
        Assert.Equal(1, otherEventRollup.Count);
    }

    [Fact]
    public async Task ATenantsRollup_NeverAbsorbsAnotherTenantsEvents()
    {
        var tenantA = new TenantId(Guid.NewGuid());
        var tenantB = new TenantId(Guid.NewGuid());
        var hour = new DateTimeOffset(2026, 8, 18, 11, 0, 0, TimeSpan.Zero);

        await SeedAsync(tenantA, SomeEvent, hour.AddMinutes(1));
        await SeedAsync(tenantA, SomeEvent, hour.AddMinutes(2));
        await SeedAsync(tenantB, SomeEvent, hour.AddMinutes(3));

        await using var db = Analytics();
        await Projector(db).ProjectAsync(500, CancellationToken.None);

        var rollupA = await db.EventRollups.SingleAsync(r => r.TenantId == tenantA && r.EventType == SomeEvent && r.BucketStartUtc == hour);
        var rollupB = await db.EventRollups.SingleAsync(r => r.TenantId == tenantB && r.EventType == SomeEvent && r.BucketStartUtc == hour);

        Assert.Equal(2, rollupA.Count);
        Assert.Equal(1, rollupB.Count);
    }

    // OutboxMessage.TenantId is null for platform-owned aggregates, and that null must survive into the
    // rollup as PLATFORM SCOPE — a separate, addressable bucket, never folded into a tenant's numbers or
    // dropped.
    [Fact]
    public async Task APlatformScopedEvent_RollsUpUnderNullTenant_NotDroppedOrMisattributed()
    {
        var hour = new DateTimeOffset(2026, 8, 18, 12, 0, 0, TimeSpan.Zero);
        var marker = $"FlowOS.Modules.Test.Events.PlatformEvent.{Guid.NewGuid():N}";

        await SeedAsync(null, marker, hour.AddMinutes(1));

        await using var db = Analytics();
        await Projector(db).ProjectAsync(500, CancellationToken.None);

        var rollup = await db.EventRollups.SingleAsync(r => r.EventType == marker);
        Assert.Null(rollup.TenantId);
        Assert.Equal(1, rollup.Count);
    }

    [Fact]
    public async Task RecognizedPaymentsEvents_LandTheProviderAndOutcomeDimension()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var hour = new DateTimeOffset(2026, 8, 18, 13, 0, 0, TimeSpan.Zero);

        await SeedAsync(tenant, PaymentCompleted, hour.AddMinutes(1));
        await SeedAsync(tenant, MonobankPaymentFailed, hour.AddMinutes(2));

        await using var db = Analytics();
        await Projector(db).ProjectAsync(500, CancellationToken.None);

        var liqpay = await db.PaymentFunnelRollups.SingleAsync(r =>
            r.TenantId == tenant && r.Provider == "LiqPay" && r.Outcome == "Completed" && r.BucketStartUtc == hour);
        var monobank = await db.PaymentFunnelRollups.SingleAsync(r =>
            r.TenantId == tenant && r.Provider == "Monobank" && r.Outcome == "Failed" && r.BucketStartUtc == hour);

        Assert.Equal(1, liqpay.Count);
        Assert.Equal(1, monobank.Count);
    }

    // An event type the extractor does not recognize is not an error — most event types are not part of
    // the payments funnel. It must still be counted generically and must land no funnel row at all.
    [Fact]
    public async Task AnUnrecognizedEventType_IsCountedGenerically_AndLandsNoFunnelRow()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var hour = new DateTimeOffset(2026, 8, 18, 14, 0, 0, TimeSpan.Zero);
        var marker = $"FlowOS.Modules.Test.Events.Unrecognized.{Guid.NewGuid():N}";

        await SeedAsync(tenant, marker, hour.AddMinutes(1));

        await using var db = Analytics();
        await Projector(db).ProjectAsync(500, CancellationToken.None);

        var rollup = await db.EventRollups.SingleAsync(r => r.TenantId == tenant && r.EventType == marker);
        Assert.Equal(1, rollup.Count);
        Assert.False(await db.PaymentFunnelRollups.AnyAsync(r => r.TenantId == tenant && r.BucketStartUtc == hour && r.Provider != ""));
    }

    // The malformed-payload case from the DoD: an extractor that throws (simulating bad JSON) must not
    // stall the cursor or lose the generic count — only the funnel-specific dimension is missing.
    [Fact]
    public async Task AThrowingExtractor_DoesNotStallTheCursor_RowStillCountedGenerically()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var hour = new DateTimeOffset(2026, 8, 18, 15, 0, 0, TimeSpan.Zero);

        await SeedAsync(tenant, SomeEvent, hour.AddMinutes(1));
        await SeedAsync(tenant, OtherEvent, hour.AddMinutes(2));

        await using var db = Analytics();
        var processed = await Projector(db, new ThrowingExtractor()).ProjectAsync(500, CancellationToken.None);

        Assert.Equal(2, processed);
        var someEventRollup = await db.EventRollups.SingleAsync(r => r.TenantId == tenant && r.EventType == SomeEvent);
        var otherEventRollup = await db.EventRollups.SingleAsync(r => r.TenantId == tenant && r.EventType == OtherEvent);
        Assert.Equal(1, someEventRollup.Count);
        Assert.Equal(1, otherEventRollup.Count);

        var cursor = await db.Cursors.SingleAsync();
        Assert.True(cursor.LastProcessedSequence > 0);
    }

    // Exactly-once projection over at-least-once delivery: a second run over the SAME range (the cursor
    // has already advanced past every seeded row) must not double the counts.
    [Fact]
    public async Task RunningTwice_OverTheSameRange_DoesNotDoubleCount()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var hour = new DateTimeOffset(2026, 8, 18, 16, 0, 0, TimeSpan.Zero);

        await SeedAsync(tenant, SomeEvent, hour.AddMinutes(1));
        await SeedAsync(tenant, SomeEvent, hour.AddMinutes(2));

        await using (var first = Analytics())
        {
            var processed = await Projector(first).ProjectAsync(500, CancellationToken.None);
            Assert.Equal(2, processed);
        }

        await using (var second = Analytics())
        {
            var processed = await Projector(second).ProjectAsync(500, CancellationToken.None);
            Assert.Equal(0, processed); // nothing past the cursor — the point of the cursor
        }

        await using var verify = Analytics();
        var rollup = await verify.EventRollups.SingleAsync(r => r.TenantId == tenant && r.EventType == SomeEvent);
        Assert.Equal(2, rollup.Count);
    }

    // The property that justifies this whole design over Prometheus counters: reset the cursor, drop
    // the rollups, run again, and the numbers must come back IDENTICAL — because the projection is a
    // pure function of (log contents, cursor position).
    //
    // AnalyticsCursor is a SINGLETON row over the whole log, and this class fixture's Postgres container
    // (and its outbox log) is shared across every test method in this file — so a rebuild here touches
    // every tenant every other test in the class has seeded, not just this test's own. That is fine and
    // does not corrupt sibling tests (their assertions already ran against a snapshot in time), but it
    // means the ONLY thing this test may compare is the FULL table state before and after — snapshotting
    // just "this tenant's" rows would be comparing against a table that a full rebuild does not leave
    // isolated by tenant.
    [Fact]
    public async Task ResettingTheCursorAndDroppingTheRollups_ReproducesIdenticalNumbers()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var hour = new DateTimeOffset(2026, 8, 18, 17, 0, 0, TimeSpan.Zero);

        await SeedAsync(tenant, SomeEvent, hour.AddMinutes(1));
        await SeedAsync(tenant, SomeEvent, hour.AddMinutes(2));
        await SeedAsync(tenant, OtherEvent, hour.AddMinutes(3));
        await SeedAsync(tenant, PaymentCompleted, hour.AddMinutes(4));

        await using (var db = Analytics())
        {
            while (await Projector(db).ProjectAsync(500, CancellationToken.None) > 0)
            {
            }
        }

        var before = await SnapshotAsync();

        // Rebuild: drop the cursor and every rollup row, then replay the WHOLE log from scratch.
        await using (var reset = Analytics())
        {
            var cursor = await reset.Cursors.SingleAsync();
            reset.Remove(cursor);
            reset.EventRollups.RemoveRange(reset.EventRollups);
            reset.PaymentFunnelRollups.RemoveRange(reset.PaymentFunnelRollups);
            await reset.SaveChangesAsync();
        }

        await using (var db = Analytics())
        {
            while (await Projector(db).ProjectAsync(500, CancellationToken.None) > 0)
            {
            }
        }

        var after = await SnapshotAsync();

        Assert.Equal(before.EventCounts, after.EventCounts);
        Assert.Equal(before.FunnelCounts, after.FunnelCounts);
    }

    private async Task<(
        SortedDictionary<string, long> EventCounts,
        SortedDictionary<string, long> FunnelCounts)> SnapshotAsync()
    {
        await using var db = Analytics();

        var eventCounts = new SortedDictionary<string, long>(StringComparer.Ordinal);
        foreach (var r in await db.EventRollups.ToListAsync())
        {
            eventCounts[$"{r.TenantId}|{r.EventType}|{r.BucketStartUtc:O}"] = r.Count;
        }

        var funnelCounts = new SortedDictionary<string, long>(StringComparer.Ordinal);
        foreach (var r in await db.PaymentFunnelRollups.ToListAsync())
        {
            funnelCounts[$"{r.TenantId}|{r.Provider}|{r.Outcome}|{r.BucketStartUtc:O}"] = r.Count;
        }

        return (eventCounts, funnelCounts);
    }
}
