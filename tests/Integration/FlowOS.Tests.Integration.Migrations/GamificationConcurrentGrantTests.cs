using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.Modules.Gamification.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// ADR-0029 / #8796 — two deliveries of one event both pass the handlers' «already there?» check and both insert; the unique index over
// (tenant, subject, source|type) refuses the second. Before this the second delivery threw a raw DbUpdateException out of the outbox
// handler and was retried as a failure; now the repository says gamification.conflict and the handler runs again, finds the winner's row
// and returns as the no-op it meant to be. Real server on purpose: the index (NULLS NOT DISTINCT) has no in-memory equivalent.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class GamificationConcurrentGrantTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset At = new(2026, 10, 27, 12, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_gamification_concurrent_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new GamificationDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<GamificationDbContext> Options() =>
        new DbContextOptionsBuilder<GamificationDbContext>().UseNpgsql(_connectionString).Options;

    // A teacher-plan subject: a platform actor with no tenant, the NULLS NOT DISTINCT case the index exists for.
    private static GamificationSubject ATeacher() => GamificationSubject.OfActor(PlatformActorId.New());

    [Fact]
    public async Task TwoInsertsOfOnePointSource_TheSecondSaveSaysConflict()
    {
        var subject = ATeacher();
        await using var first = new GamificationDbContext(Options());
        await using var second = new GamificationDbContext(Options());
        var firstRepository = new PointTransactionRepository(first);
        var secondRepository = new PointTransactionRepository(second);
        await firstRepository.AddAsync(PointTransaction.Award(null, subject, 5, "src:1", "test", At), CancellationToken.None);
        await secondRepository.AddAsync(PointTransaction.Award(null, subject, 5, "src:1", "test", At), CancellationToken.None);

        await firstRepository.SaveChangesAsync(CancellationToken.None);
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => secondRepository.SaveChangesAsync(CancellationToken.None));

        Assert.Equal(GamificationConflict.Code, refused.Message);
    }

    [Fact]
    public async Task TwoInsertsOfOneAchievement_TheSecondSaveSaysConflict()
    {
        var subject = ATeacher();
        await using var first = new GamificationDbContext(Options());
        await using var second = new GamificationDbContext(Options());
        var firstRepository = new AchievementRepository(first);
        var secondRepository = new AchievementRepository(second);
        await firstRepository.AddAsync(Achievement.Create(null, subject, AchievementType.FirstBooking), CancellationToken.None);
        await secondRepository.AddAsync(Achievement.Create(null, subject, AchievementType.FirstBooking), CancellationToken.None);

        await firstRepository.SaveChangesAsync(CancellationToken.None);
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => secondRepository.SaveChangesAsync(CancellationToken.None));

        Assert.Equal(GamificationConflict.Code, refused.Message);
    }

    [Fact]
    public async Task TwoInsertsOfOneRewardGrantSource_TheSecondSaveSaysConflict()
    {
        var subject = ATeacher();
        var badge = BadgeSpec.Create("First", BadgeSpec.IconKeys[0], null);
        var rule = RewardRuleId.New();
        await using var first = new GamificationDbContext(Options());
        await using var second = new GamificationDbContext(Options());
        var firstRepository = new RewardGrantRepository(first);
        var secondRepository = new RewardGrantRepository(second);
        await firstRepository.AddAsync(RewardGrant.GrantBadgeFromRule(null, subject, rule, badge, "src:1", At), CancellationToken.None);
        await secondRepository.AddAsync(RewardGrant.GrantBadgeFromRule(null, subject, rule, badge, "src:1", At), CancellationToken.None);

        await firstRepository.SaveChangesAsync(CancellationToken.None);
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => secondRepository.SaveChangesAsync(CancellationToken.None));

        Assert.Equal(GamificationConflict.Code, refused.Message);
    }

    [Fact]
    public async Task TwoHandlersAwardingOneSource_BothReturn_AndOnePointTransactionExists()
    {
        var subject = ATeacher();

        async Task AwardAsync()
        {
            await using var ctx = new GamificationDbContext(Options());
            await new AwardPointsHandler(new PointTransactionRepository(ctx))
                .HandleAsync(new AwardPointsCommand(null, subject, 5, "src:race", "test"), CancellationToken.None);
        }

        await Task.WhenAll(AwardAsync(), AwardAsync());

        await using var check = new GamificationDbContext(Options());
        Assert.Equal(1, await check.PointTransactions.CountAsync(t => t.SubjectId == subject.Id));
    }
}
