using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.Events;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Gamification.Domain;

file sealed class FakeAchievementRepository : IAchievementRepository
{
    private readonly List<Achievement> _store = [];
    public Task<Achievement?> FindAsync(TenantId tenantId, AchievementClientId clientId, AchievementType type, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(a => a.TenantId == tenantId && a.ClientId == clientId && a.Type == type));
    public Task<IReadOnlyList<Achievement>> GetByClientAsync(TenantId tenantId, AchievementClientId clientId, int skip, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Achievement>>(_store.Where(a => a.TenantId == tenantId && a.ClientId == clientId).Skip(skip).Take(take).ToList());
    public Task<int> CountByClientAsync(TenantId tenantId, AchievementClientId clientId, CancellationToken ct)
        => Task.FromResult(_store.Count(a => a.TenantId == tenantId && a.ClientId == clientId));
    public Task AddAsync(Achievement a, CancellationToken ct) { _store.Add(a); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

public sealed class GamificationTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly AchievementClientId Client = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    // ── Achievement aggregate ────────────────────────────────────────────

    [Fact]
    public void Unlock_FirstTime_EmitsAchievementUnlocked()
    {
        var a = Achievement.Create(Tenant, Client, AchievementType.FirstBooking);
        var result = a.Unlock("booking:123", Now);
        Assert.True(result);
        Assert.True(a.IsUnlocked);
        Assert.Single(a.DomainEvents.OfType<AchievementUnlocked>());
    }

    [Fact]
    public void Unlock_SecondTime_IsIdempotent()
    {
        var a = Achievement.Create(Tenant, Client, AchievementType.FirstBooking);
        a.Unlock("booking:123", Now);
        var result = a.Unlock("booking:456", Now);
        Assert.False(result);
        Assert.Single(a.DomainEvents.OfType<AchievementUnlocked>());
    }

    // ── UnlockAchievementHandler ─────────────────────────────────────────

    [Fact]
    public async Task UnlockAchievement_NewAchievement_CreatesAndUnlocks()
    {
        var repo = new FakeAchievementRepository();
        var dto = await new UnlockAchievementHandler(repo).HandleAsync(
            new UnlockAchievementCommand(Tenant, Client, AchievementType.FirstAttendance, "att:abc"),
            CancellationToken.None);
        Assert.True(dto.IsUnlocked);
        Assert.Equal("FirstAttendance", dto.Type);
    }

    [Fact]
    public async Task UnlockAchievement_AlreadyUnlocked_IsIdempotent()
    {
        var repo = new FakeAchievementRepository();
        var handler = new UnlockAchievementHandler(repo);
        await handler.HandleAsync(new UnlockAchievementCommand(Tenant, Client, AchievementType.FirstBooking, "b:1"), CancellationToken.None);
        var dto = await handler.HandleAsync(new UnlockAchievementCommand(Tenant, Client, AchievementType.FirstBooking, "b:2"), CancellationToken.None);
        Assert.True(dto.IsUnlocked);
    }

    [Fact]
    public async Task GetClientAchievements_ReturnsTenantScoped()
    {
        var other = TenantId.New();
        var repo = new FakeAchievementRepository();
        var handler = new UnlockAchievementHandler(repo);
        await handler.HandleAsync(new UnlockAchievementCommand(Tenant, Client, AchievementType.FirstBooking, "b:1"), CancellationToken.None);
        await handler.HandleAsync(new UnlockAchievementCommand(Tenant, Client, AchievementType.FirstAttendance, "a:1"), CancellationToken.None);
        await handler.HandleAsync(new UnlockAchievementCommand(other, Client, AchievementType.FirstBooking, "b:2"), CancellationToken.None);

        var result = await new GetClientAchievementsQueryHandler(repo).HandleAsync(
            new GetClientAchievementsQuery(Tenant, Client, FlowOS.BuildingBlocks.Application.Pagination.PageRequest.Of(1, 100)), CancellationToken.None);

        Assert.Equal(2, result.Items.Count);
        Assert.All(result.Items, dto => Assert.True(dto.IsUnlocked));
    }
}
