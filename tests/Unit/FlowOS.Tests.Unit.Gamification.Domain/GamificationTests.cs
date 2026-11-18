using FlowOS.BuildingBlocks.Domain.Platform;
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
    public Task<Achievement?> FindAsync(TenantId? tenantId, GamificationSubject subject, AchievementType type, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(a => a.TenantId == tenantId && a.Subject == subject && a.Type == type));
    public Task<IReadOnlyList<Achievement>> GetBySubjectAsync(TenantId? tenantId, GamificationSubject subject, int skip, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Achievement>>(_store.Where(a => a.TenantId == tenantId && a.Subject == subject).Skip(skip).Take(take).ToList());
    public Task<IReadOnlyList<Achievement>> GetUnlockedInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Achievement>>(_store
            .Where(a => a.TenantId == tenantId && a.IsUnlocked && a.UnlockedAt >= from && a.UnlockedAt <= to)
            .OrderByDescending(a => a.UnlockedAt)
            .ToList());
    public Task<int> CountBySubjectAsync(TenantId? tenantId, GamificationSubject subject, CancellationToken ct)
        => Task.FromResult(_store.Count(a => a.TenantId == tenantId && a.Subject == subject));
    public Task<IReadOnlyList<Achievement>> GetHeldByActorAsync(PlatformActorId actorId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Achievement>>(_store.Where(a => a.Subject == GamificationSubject.OfActor(actorId)).ToList());
    public Task AddAsync(Achievement a, CancellationToken ct) { _store.Add(a); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

public sealed class GamificationTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly GamificationSubject Client = GamificationSubject.OfClient(Guid.NewGuid());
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
}
