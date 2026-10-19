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

    // ── GetTenantAchievementsInWindowQuery (#2506 — the «Досягнення» cell's read) ─────────

    [Fact]
    public async Task GetTenantAchievementsInWindow_ReturnsEveryClientsUnlocks_NotOneClients()
    {
        // The whole point of the fold: the retired screen could only answer "what has THIS client
        // earned?" — the cell answers "who is progressing?", so a second client's unlock must appear.
        var otherClient = GamificationSubject.OfClient(Guid.NewGuid());
        var repo = new FakeAchievementRepository();
        var unlock = new UnlockAchievementHandler(repo);
        await unlock.HandleAsync(new UnlockAchievementCommand(Tenant, Client, AchievementType.FirstBooking, "b:1"), CancellationToken.None);
        await unlock.HandleAsync(new UnlockAchievementCommand(Tenant, otherClient, AchievementType.FirstPayment, "p:1"), CancellationToken.None);

        var result = await Window(repo, Now.AddDays(-90), Now.AddMinutes(1));

        Assert.Equal(2, result.Count);
        Assert.Contains(result, a => a.ClientId == otherClient.Id);
    }

    [Fact]
    public async Task GetTenantAchievementsInWindow_IsTenantScoped()
    {
        var other = TenantId.New();
        var repo = new FakeAchievementRepository();
        var unlock = new UnlockAchievementHandler(repo);
        await unlock.HandleAsync(new UnlockAchievementCommand(Tenant, Client, AchievementType.FirstBooking, "b:1"), CancellationToken.None);
        await unlock.HandleAsync(new UnlockAchievementCommand(other, Client, AchievementType.FirstBooking, "b:2"), CancellationToken.None);

        var result = await Window(repo, Now.AddDays(-90), Now.AddMinutes(1));

        Assert.Single(result);
    }

    [Fact]
    public async Task GetTenantAchievementsInWindow_ExcludesUnlocksOutsideTheWindow()
    {
        // The window is the cell's only bound — a leak past it means the drum silently grows without end,
        // which is the unbounded table the fold exists to abolish.
        var repo = new FakeAchievementRepository();
        await new UnlockAchievementHandler(repo).HandleAsync(
            new UnlockAchievementCommand(Tenant, Client, AchievementType.FirstBooking, "b:1"), CancellationToken.None);

        var result = await Window(repo, Now.AddDays(-90), Now.AddDays(-1));

        Assert.Empty(result);
    }

    private static Task<IReadOnlyList<AchievementDto>> Window(IAchievementRepository repo, DateTimeOffset from, DateTimeOffset to) =>
        new GetTenantAchievementsInWindowQueryHandler(repo)
            .HandleAsync(new GetTenantAchievementsInWindowQuery(Tenant, from, to), CancellationToken.None);
}
