using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Analytics;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.LearningPaths.Domain.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #6574 (Gamification S5, DEC-154, D25-K8) — «who is progressing» is answered by the EventRollup mechanism of #4148/#4149, not by a
// Gamification-specific read model. EventRollup counts EVERY event type by (tenant, type, hour), keyed by the type's full name, so the
// four events of a learning plan are covered the moment the outbox carries them; what this suite pins is the part that could silently
// break that — the real type names (a rename or a move splits the series), the tenant each series lands under, and the platform scope.
//
// What the rollup CANNOT answer, and the tests below say so rather than leave it to be discovered: it counts events, it has no subject and
// no plan dimension — so it says «how many started / finished / withdrew in this space this hour», never «who» — and a teacher's plan
// has no tenant, so its events fold into the one platform-scope bucket of their type and cannot be told from another teacher's.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class PlanProgressRollupTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public PlanProgressRollupTests(OutboxFixture db) => _db = db;

    private static readonly string[] PlanEvents =
    [
        typeof(StudentEnrolled).FullName!,
        typeof(StepCompleted).FullName!,
        typeof(EnrollmentCompleted).FullName!,
        typeof(EnrollmentWithdrawn).FullName!,
    ];

    private OutboxDbContext Log() => new(new DbContextOptionsBuilder<OutboxDbContext>().UseNpgsql(_db.ConnectionString).Options);

    private AnalyticsDbContext Analytics() => new(new DbContextOptionsBuilder<AnalyticsDbContext>().UseNpgsql(_db.ConnectionString).Options);

    private static AnalyticsProjector Projector(AnalyticsDbContext db) =>
        new(db, [], TimeProvider.System, NullLogger<AnalyticsProjector>.Instance);

    private async Task SeedAsync(TenantId? tenant, string eventType, DateTimeOffset at)
    {
        await using var log = Log();
        log.Messages.Add(OutboxMessage.For(tenant, eventType, "{}", at));
        await log.SaveChangesAsync();
    }

    private static async Task<long> CountAsync(AnalyticsDbContext db, TenantId? tenant, string eventType, DateTimeOffset hour) =>
        (await db.EventRollups.Where(r => r.TenantId == tenant && r.EventType == eventType && r.BucketStartUtc == hour).ToListAsync())
            .Sum(r => r.Count);

    [Fact]
    public void ThePlanEventsCarryTheirOwnDistinctTypeNames()
    {
        // The series are keyed by the full name: four distinct, namespaced names, none shared with another module's event.
        Assert.Equal(4, PlanEvents.Distinct().Count());
        Assert.All(PlanEvents, n => Assert.StartsWith("FlowOS.Modules.LearningPaths.Domain.Events.", n));
    }

    [Fact]
    public async Task ASpacesPlanProgress_IsCountedPerEventType_ForThatSpaceOnly()
    {
        var studioA = new TenantId(Guid.NewGuid());
        var studioB = new TenantId(Guid.NewGuid());
        var hour = new DateTimeOffset(2026, 10, 19, 9, 0, 0, TimeSpan.Zero);

        // Studio A: 3 enrolled, 2 steps, 1 completed, 1 withdrawn. Studio B: 1 enrolled — it must never reach A's numbers.
        for (var i = 0; i < 3; i++) await SeedAsync(studioA, PlanEvents[0], hour.AddMinutes(1 + i));
        for (var i = 0; i < 2; i++) await SeedAsync(studioA, PlanEvents[1], hour.AddMinutes(10 + i));
        await SeedAsync(studioA, PlanEvents[2], hour.AddMinutes(20));
        await SeedAsync(studioA, PlanEvents[3], hour.AddMinutes(30));
        await SeedAsync(studioB, PlanEvents[0], hour.AddMinutes(5));

        await using var db = Analytics();
        await Projector(db).ProjectAsync(500, CancellationToken.None);

        Assert.Equal(3, await CountAsync(db, studioA, PlanEvents[0], hour));
        Assert.Equal(2, await CountAsync(db, studioA, PlanEvents[1], hour));
        Assert.Equal(1, await CountAsync(db, studioA, PlanEvents[2], hour));
        Assert.Equal(1, await CountAsync(db, studioA, PlanEvents[3], hour));
        Assert.Equal(1, await CountAsync(db, studioB, PlanEvents[0], hour));
        Assert.Equal(0, await CountAsync(db, studioB, PlanEvents[1], hour));
    }

    [Fact]
    public async Task AnHourBoundary_SplitsTheCount_SoAPeriodIsASumOfBuckets()
    {
        var studio = new TenantId(Guid.NewGuid());
        var hour = new DateTimeOffset(2026, 10, 19, 11, 0, 0, TimeSpan.Zero);

        await SeedAsync(studio, PlanEvents[2], hour.AddMinutes(59));
        await SeedAsync(studio, PlanEvents[2], hour.AddMinutes(60));

        await using var db = Analytics();
        await Projector(db).ProjectAsync(500, CancellationToken.None);

        Assert.Equal(1, await CountAsync(db, studio, PlanEvents[2], hour));
        Assert.Equal(1, await CountAsync(db, studio, PlanEvents[2], hour.AddHours(1)));
    }

    [Fact]
    public async Task ATeachersPlanEvents_FoldIntoThePlatformScope_SoTheyCannotBeAttributedToATeacher()
    {
        // The limit, pinned: a teacher's plan has no tenant (DEC-146), so OutboxMessage.TenantId is null and the rollup keeps it as platform
        // scope — one bucket per type for EVERY teacher together. «Who is progressing» for a teacher's own students cannot come from here;
        // it needs a dimension (the plan owner) or the enrollments themselves.
        var hour = new DateTimeOffset(2026, 10, 19, 13, 0, 0, TimeSpan.Zero);
        var studio = new TenantId(Guid.NewGuid());
        await SeedAsync(null, PlanEvents[1], hour.AddMinutes(1)); // teacher one
        await SeedAsync(null, PlanEvents[1], hour.AddMinutes(2)); // teacher two
        await SeedAsync(studio, PlanEvents[1], hour.AddMinutes(3));

        await using var db = Analytics();
        await Projector(db).ProjectAsync(500, CancellationToken.None);

        Assert.True(await CountAsync(db, null, PlanEvents[1], hour) >= 2);
        Assert.Equal(1, await CountAsync(db, studio, PlanEvents[1], hour));
        Assert.DoesNotContain(typeof(EventRollup).GetProperties().Select(p => p.Name), n => n.Contains("Owner") || n.Contains("Subject") || n.Contains("Plan"));
    }
}
