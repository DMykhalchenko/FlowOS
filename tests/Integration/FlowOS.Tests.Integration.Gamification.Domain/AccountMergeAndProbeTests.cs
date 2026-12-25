using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.Modules.Gamification.Infrastructure.PlatformAdmin;
using FlowOS.Modules.Gamification.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Gamification.Domain;

// DEC-137 §4/§6 and DEC-154 item 2 — the module's step of the orchestrated account merge, and its emptiness probe.
// A retired platform actor's rows move to the survivor; a CRM client or a tenant that happens to share the retired
// Guid is never touched, and the probe reads Kind AND Id for the same reason (ADR-0019).
[Trait("Category", "RequiresContainer")]
[Collection(GamificationPostgresCollection.Name)]
public sealed class AccountMergeAndProbeTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 10, 19, 12, 0, 0, TimeSpan.Zero);
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"gamification_merge_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = NewContext();
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private GamificationDbContext NewContext() =>
        new(new DbContextOptionsBuilder<GamificationDbContext>().UseNpgsql(_connectionString).Options);

    private async Task SaveAsync(params object[] aggregates)
    {
        await using var ctx = NewContext();
        foreach (var aggregate in aggregates)
            ctx.Add(aggregate);
        await ctx.SaveChangesAsync();
    }

    private async Task MergeAsync(PlatformActorId survivor, PlatformActorId retired)
    {
        await using var ctx = NewContext();
        await new MoveGamificationOnMergeHandler(
                new AchievementRepository(ctx), new PointTransactionRepository(ctx),
                new RewardGrantRepository(ctx), new RewardRepository(ctx), new RewardRuleRepository(ctx), new AttendedVisitRepository(ctx))
            .HandleAsync(new MoveGamificationOnMergeCommand(survivor.Value, retired.Value), CancellationToken.None);
    }

    private static Achievement Unlocked(TenantId? tenant, GamificationSubject subject, AchievementType type)
    {
        var a = Achievement.Create(tenant, subject, type);
        a.Unlock("t:1", Now);
        return a;
    }

    [Fact]
    public async Task Merge_MovesTheRetiredActorsRows_AndNothingThatOnlySharesItsGuid()
    {
        var retired = PlatformActorId.New();
        var survivor = PlatformActorId.New();
        var asActor = GamificationSubject.OfActor(retired);
        var tenant = TenantId.New();
        var clientWithTheSameGuid = GamificationSubject.OfClient(retired.Value);
        var studioWithTheSameGuid = RewardOwner.Studio(new TenantId(retired.Value));

        var actorAchievement = Unlocked(null, asActor, AchievementType.FirstAttendance);
        var actorPoints = PointTransaction.Award(null, asActor, 40, "step:1", "r", Now);
        var actorGrant = RewardGrant.Grant(null, asActor, RewardId.New(), 10, "badge:1", Now);
        var teachersReward = Reward.Create(RewardOwner.Practitioner(retired), "Badge", 10);
        var clientAchievement = Unlocked(tenant, clientWithTheSameGuid, AchievementType.FirstBooking);
        var studiosReward = Reward.Create(studioWithTheSameGuid, "Free class", 100);
        await SaveAsync(actorAchievement, actorPoints, actorGrant, teachersReward, clientAchievement, studiosReward);

        await MergeAsync(survivor, retired);

        await using var ctx = NewContext();
        var achievements = new AchievementRepository(ctx);
        var points = new PointTransactionRepository(ctx);
        var rewards = new RewardRepository(ctx);

        var movedAchievement = Assert.Single(await achievements.GetHeldByActorAsync(survivor, CancellationToken.None));
        Assert.Equal(actorAchievement.Id, movedAchievement.Id);
        Assert.Empty(await achievements.GetHeldByActorAsync(retired, CancellationToken.None));
        Assert.Equal(actorPoints.Id, Assert.Single(await points.GetHeldByActorAsync(survivor, CancellationToken.None)).Id);
        Assert.Equal(actorGrant.Id, Assert.Single(await new RewardGrantRepository(ctx).GetHeldByActorAsync(survivor, CancellationToken.None)).Id);
        Assert.Equal(teachersReward.Id, Assert.Single(await rewards.GetOwnedByActorAsync(survivor, CancellationToken.None)).Id);
        Assert.Empty(await rewards.GetOwnedByActorAsync(retired, CancellationToken.None));

        // What only shared the retired Guid stays exactly where it was.
        Assert.Equal(clientAchievement.Id,
            (await achievements.FindAsync(tenant, clientWithTheSameGuid, AchievementType.FirstBooking, CancellationToken.None))?.Id);
        Assert.Equal(studioWithTheSameGuid, (await rewards.FindAsync(new TenantId(retired.Value), studiosReward.Id, CancellationToken.None))?.Owner);
    }

    [Fact]
    public async Task Merge_IsRerunnable_AFreshRedeliveryFindsNothingLeft()
    {
        var retired = PlatformActorId.New();
        var survivor = PlatformActorId.New();
        await SaveAsync(PointTransaction.Award(null, GamificationSubject.OfActor(retired), 40, "step:1", "r", Now));

        await MergeAsync(survivor, retired);
        await MergeAsync(survivor, retired);

        await using var ctx = NewContext();
        var points = new PointTransactionRepository(ctx);
        Assert.Equal(40, await points.GetBalanceAsync(null, GamificationSubject.OfActor(survivor), CancellationToken.None));
        Assert.Equal(0, await points.GetBalanceAsync(null, GamificationSubject.OfActor(retired), CancellationToken.None));
    }

    [Fact]
    public async Task Merge_SkipsARowThatWouldCollide_AndStillMovesTheRest()
    {
        var retired = PlatformActorId.New();
        var survivor = PlatformActorId.New();
        var asRetired = GamificationSubject.OfActor(retired);
        var asSurvivor = GamificationSubject.OfActor(survivor);
        // The survivor already holds the same achievement type and the same point source: the unique index would refuse both moves.
        var survivorsAchievement = Unlocked(null, asSurvivor, AchievementType.FirstAttendance);
        var retiredCollidingAchievement = Unlocked(null, asRetired, AchievementType.FirstAttendance);
        var retiredOtherAchievement = Unlocked(null, asRetired, AchievementType.TenAttendances);
        var survivorsPoints = PointTransaction.Award(null, asSurvivor, 5, "step:1", "r", Now);
        var retiredCollidingPoints = PointTransaction.Award(null, asRetired, 40, "step:1", "r", Now);
        var retiredOtherPoints = PointTransaction.Award(null, asRetired, 7, "step:2", "r", Now);
        await SaveAsync(survivorsAchievement, retiredCollidingAchievement, retiredOtherAchievement,
            survivorsPoints, retiredCollidingPoints, retiredOtherPoints);

        await MergeAsync(survivor, retired);

        await using var ctx = NewContext();
        var achievements = new AchievementRepository(ctx);
        var points = new PointTransactionRepository(ctx);
        // The colliding rows keep the retired id (the trade Booking and LearningPaths make); the others moved.
        Assert.Equal(retiredCollidingAchievement.Id, Assert.Single(await achievements.GetHeldByActorAsync(retired, CancellationToken.None)).Id);
        Assert.Equal(2, (await achievements.GetHeldByActorAsync(survivor, CancellationToken.None)).Count);
        Assert.Equal(retiredCollidingPoints.Id, Assert.Single(await points.GetHeldByActorAsync(retired, CancellationToken.None)).Id);
        Assert.Equal(12, await points.GetBalanceAsync(null, asSurvivor, CancellationToken.None));
    }

    [Fact]
    public async Task Probe_IsNonZeroForAnActorHoldingARow_ZeroForOneWithNone()
    {
        var holder = PlatformActorId.New();
        var teacher = PlatformActorId.New();
        await SaveAsync(
            Unlocked(null, GamificationSubject.OfActor(holder), AchievementType.FirstAttendance),
            Reward.Create(RewardOwner.Practitioner(teacher), "Badge", 0));

        await using var ctx = NewContext();
        var probe = new GamificationActorEmptinessProbe(ctx);

        Assert.Equal("Gamification.Subject", probe.SourceName);
        Assert.Equal(ProbeAnswer.NonZero, await probe.ProbeAsync(holder, CancellationToken.None));
        Assert.Equal(ProbeAnswer.NonZero, await probe.ProbeAsync(teacher, CancellationToken.None));
        Assert.Equal(ProbeAnswer.Zero, await probe.ProbeAsync(PlatformActorId.New(), CancellationToken.None));
    }

    [Fact]
    public async Task Probe_ReadsKindAndId_ANeighbourSharingTheGuidIsNotThisPersonsRow()
    {
        var actor = PlatformActorId.New();
        var tenant = TenantId.New();
        // A CRM client and a studio that happen to carry the actor's Guid: neither is the actor's data.
        await SaveAsync(
            Unlocked(tenant, GamificationSubject.OfClient(actor.Value), AchievementType.FirstBooking),
            PointTransaction.Award(tenant, GamificationSubject.OfClient(actor.Value), 10, "s", "r", Now),
            Reward.Create(RewardOwner.Studio(new TenantId(actor.Value)), "Free class", 100));

        await using var ctx = NewContext();

        Assert.Equal(ProbeAnswer.Zero, await new GamificationActorEmptinessProbe(ctx).ProbeAsync(actor, CancellationToken.None));
    }
}
