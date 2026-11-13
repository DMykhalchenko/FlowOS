using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.Events;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Gamification.Domain;

file sealed class FakePointTransactionRepository : IPointTransactionRepository
{
    public readonly List<PointTransaction> Store = [];
    public Task<bool> ExistsBySourceAsync(TenantId? t, GamificationSubject s, string source, CancellationToken ct)
        => Task.FromResult(Store.Any(x => x.TenantId == t && x.Subject == s && x.Source == source));
    public Task<int> GetBalanceAsync(TenantId? t, GamificationSubject c, CancellationToken ct)
        => Task.FromResult(Store.Where(x => x.TenantId == t && x.Subject == c).Sum(x => x.Delta));
    public Task<IReadOnlyList<LeaderboardEntryDto>> GetLeaderboardAsync(TenantId t, int topN, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<LeaderboardEntryDto>>(
            Store.Where(x => x.TenantId == t && x.SubjectKind == GamificationSubjectKind.Client).GroupBy(x => x.SubjectId)
                 .Select(g => new LeaderboardEntryDto(g.Key, g.Sum(x => x.Delta)))
                 .OrderByDescending(e => e.Points).Take(topN).ToList());
    public Task<IReadOnlyList<PointTransaction>> GetBySourcePrefixesAsync(TenantId? t, GamificationSubject s, IReadOnlyList<string> prefixes, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<PointTransaction>>(
            Store.Where(x => x.TenantId == t && x.Subject == s && prefixes.Any(p => x.Source.StartsWith(p, StringComparison.Ordinal))).ToList());
    public Task<IReadOnlyList<PointTransaction>> GetHeldByActorAsync(PlatformActorId actorId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<PointTransaction>>(Store.Where(x => x.Subject == GamificationSubject.OfActor(actorId)).ToList());
    public Task AddAsync(PointTransaction tx, CancellationToken ct) { Store.Add(tx); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

file sealed class FakeRewardRepository : IRewardRepository
{
    public readonly List<Reward> Store = [];
    public Task<Reward?> FindAsync(TenantId? t, RewardId id, CancellationToken ct)
        => Task.FromResult(Store.FirstOrDefault(r => r.TenantId == t && r.Id == id));
    public Task<IReadOnlyList<Reward>> GetActiveAsync(TenantId t, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Reward>>(Store.Where(r => r.TenantId == t && r.IsActive).ToList());
    public Task<IReadOnlyList<Reward>> GetOwnedByActorAsync(PlatformActorId actorId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Reward>>(Store.Where(r => r.Owner == RewardOwner.Practitioner(actorId)).ToList());
    public Task AddAsync(Reward r, CancellationToken ct) { Store.Add(r); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

file sealed class FakeRewardGrantRepository : IRewardGrantRepository
{
    public readonly List<RewardGrant> Store = [];
    public Task<bool> ExistsBySourceAsync(TenantId? t, GamificationSubject s, string source, CancellationToken ct)
        => Task.FromResult(Store.Any(g => g.TenantId == t && g.Subject == s && g.Source == source));
    public Task<IReadOnlyList<RewardGrant>> GetHeldByActorAsync(PlatformActorId actorId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<RewardGrant>>(Store.Where(g => g.Subject == GamificationSubject.OfActor(actorId)).ToList());
    public Task<IReadOnlyList<RewardGrant>> GetRuleBadgesAsync(GamificationSubject subject, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<RewardGrant>>(Store.Where(g => g.Subject == subject && g.RuleKind == RewardKind.Badge).ToList());
    public Task AddAsync(RewardGrant g, CancellationToken ct) { Store.Add(g); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

public sealed class PointsAndRewardsTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly GamificationSubject Client = GamificationSubject.OfClient(Guid.NewGuid());

    [Fact]
    public void Award_RaisesPointsAwarded_WithPositivePoints()
    {
        var tx = PointTransaction.Award(Tenant, Client, 50, "attendance:1", "checked in", DateTimeOffset.UtcNow);
        Assert.Equal(50, tx.Delta);
        var evt = Assert.Single(tx.DomainEvents);
        var awarded = Assert.IsType<PointsAwarded>(evt);
        Assert.Equal(50, awarded.Points);
        Assert.Equal("attendance:1", awarded.Source);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Award_Rejects_NonPositivePoints(int points)
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => PointTransaction.Award(Tenant, Client, points, "s", "r", DateTimeOffset.UtcNow));
        Assert.Equal("gamification.points_must_be_positive", ex.Message);
    }

    [Fact]
    public void Spend_ProducesNegativeDelta_WithoutEvent()
    {
        var tx = PointTransaction.Spend(Tenant, Client, 30, "reward:1", "redeem", DateTimeOffset.UtcNow);
        Assert.Equal(-30, tx.Delta);
        Assert.Empty(tx.DomainEvents);
    }

    [Fact]
    public void Reward_Create_Rejects_NegativeCost()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Reward.Create(RewardOwner.Studio(Tenant), "Free class", -1));
        Assert.Equal("gamification.reward_cost_invalid", ex.Message);
    }

    [Fact]
    public void Reward_EnsureAvailable_Throws_WhenDeactivated()
    {
        var reward = Reward.Create(RewardOwner.Studio(Tenant), "Free class", 100);
        reward.Deactivate();
        var ex = Assert.Throws<InvalidOperationException>(reward.EnsureAvailable);
        Assert.Equal("gamification.reward_not_available", ex.Message);
    }

    [Fact]
    public async Task AwardPoints_IsIdempotent_PerSource()
    {
        var repo = new FakePointTransactionRepository();
        var handler = new AwardPointsHandler(repo);
        var cmd = new AwardPointsCommand(Tenant, Client, 20, "attendance:42", "x");

        await handler.HandleAsync(cmd, default);
        await handler.HandleAsync(cmd, default);

        Assert.Single(repo.Store);
        Assert.Equal(20, await repo.GetBalanceAsync(Tenant, Client, default));
    }

    [Fact]
    public async Task GrantReward_Throws_InsufficientPoints()
    {
        var points = new FakePointTransactionRepository();
        var rewards = new FakeRewardRepository();
        var grants = new FakeRewardGrantRepository();
        var reward = Reward.Create(RewardOwner.Studio(Tenant), "Free class", 100);
        rewards.Store.Add(reward);
        await new AwardPointsHandler(points).HandleAsync(new AwardPointsCommand(Tenant, Client, 30, "a:1", "x"), default);

        var handler = new GrantRewardHandler(rewards, grants, points, []);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new GrantRewardCommand(Tenant, Client, reward.Id, "grant:1"), default));
        Assert.Equal("gamification.insufficient_points", ex.Message);
    }

    [Fact]
    public async Task GrantReward_Deducts_AndIsIdempotent_OnSuccess()
    {
        var points = new FakePointTransactionRepository();
        var rewards = new FakeRewardRepository();
        var grants = new FakeRewardGrantRepository();
        var reward = Reward.Create(RewardOwner.Studio(Tenant), "Free class", 100);
        rewards.Store.Add(reward);
        await new AwardPointsHandler(points).HandleAsync(new AwardPointsCommand(Tenant, Client, 150, "a:1", "x"), default);

        var handler = new GrantRewardHandler(rewards, grants, points, []);
        var cmd = new GrantRewardCommand(Tenant, Client, reward.Id, "grant:1");
        await handler.HandleAsync(cmd, default);
        await handler.HandleAsync(cmd, default);

        Assert.Single(grants.Store);
        Assert.Equal(50, await points.GetBalanceAsync(Tenant, Client, default));
    }

    // #8059 — a reward priced at 0 (a badge) is granted with nothing spent, with or without any points held.
    [Fact]
    public async Task GrantReward_PricedAtZero_IsGrantedAndSpendsNothing_IdempotentlyAndWithZeroBalance()
    {
        var points = new FakePointTransactionRepository();
        var rewards = new FakeRewardRepository();
        var grants = new FakeRewardGrantRepository();
        var reward = Reward.Create(RewardOwner.Studio(Tenant), "Badge", 0);
        rewards.Store.Add(reward);

        var handler = new GrantRewardHandler(rewards, grants, points, []);
        var cmd = new GrantRewardCommand(Tenant, Client, reward.Id, "grant:zero");
        await handler.HandleAsync(cmd, default);
        await handler.HandleAsync(cmd, default);

        Assert.Single(grants.Store);
        Assert.Equal(0, await points.GetBalanceAsync(Tenant, Client, default));
    }
}
