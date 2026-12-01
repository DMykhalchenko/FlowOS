using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Application.Rewards;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Tests.Unit.Gamification.Domain;

// In-memory stand-ins that behave like the real repositories where it matters for the rules: every owner and subject match is on
// Kind AND Id, never on the Guid alone (ADR-0019).
internal sealed class InMemoryRewardGrantRepository : IRewardGrantRepository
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

internal sealed class InMemoryRewardRuleRepository : IRewardRuleRepository
{
    public readonly List<RewardRule> Store = [];

    public Task<RewardRule?> FindAsync(RewardOwner owner, RewardRuleId ruleId, CancellationToken ct)
        => Task.FromResult(Store.FirstOrDefault(r => r.Owner == owner && r.Id == ruleId));

    public Task<IReadOnlyList<RewardRule>> GetByOwnerAsync(RewardOwner owner, bool includeInactive, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<RewardRule>>(
            Store.Where(r => r.Owner == owner && (includeInactive || r.IsActive)).OrderByDescending(r => r.CreatedAt).ToList());

    public Task<IReadOnlyList<RewardRule>> GetForTriggerAsync(RewardOwner owner, RewardTrigger trigger, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<RewardRule>>(Store.Where(r => r.Owner == owner && r.Trigger == trigger).ToList());

    public Task<int> CountActiveAsync(RewardOwner owner, CancellationToken ct)
        => Task.FromResult(Store.Count(r => r.Owner == owner && r.IsActive));

    public Task<int> CountIssuedAsync(RewardOwner owner, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => Task.FromResult(0);

    public Task<IReadOnlyList<RewardRule>> GetOwnedByActorAsync(PlatformActorId actorId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<RewardRule>>(Store.Where(r => r.Owner == RewardOwner.Practitioner(actorId)).ToList());

    public Task AddAsync(RewardRule rule, CancellationToken ct) { Store.Add(rule); return Task.CompletedTask; }

    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

internal sealed class InMemoryAttendedVisitRepository : IAttendedVisitRepository
{
    public readonly List<AttendedVisit> Store = [];

    public Task<IReadOnlyList<AttendedVisit>> GetByOccurrenceAsync(Guid occurrenceId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<AttendedVisit>>(Store.Where(v => v.OccurrenceId == occurrenceId).ToList());

    public Task<IReadOnlyList<DateTimeOffset>> GetAttendedAtAsync(RewardOwner owner, GamificationSubject subject, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<DateTimeOffset>>(
            Store.Where(v => v.Owner == owner && v.Subject == subject && !v.IsVoided).Select(v => v.AttendedAt).ToList());

    public Task<int> CountLiveAsync(TenantId? tenantId, GamificationSubject subject, CancellationToken ct)
        => Task.FromResult(Store.Count(v => v.TenantId == tenantId && v.Subject == subject && !v.IsVoided));

    public Task<IReadOnlySet<Guid>> GetRecordedOccurrenceIdsAsync(CancellationToken ct)
        => Task.FromResult<IReadOnlySet<Guid>>(Store.Select(v => v.OccurrenceId).ToHashSet());

    public Task<IReadOnlyList<AttendedVisit>> GetLiveBySubjectAsync(GamificationSubject subject, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<AttendedVisit>>(Store.Where(v => v.Subject == subject && !v.IsVoided).ToList());

    public Task<IReadOnlyList<AttendedVisit>> GetHeldByActorAsync(PlatformActorId actorId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<AttendedVisit>>(Store.Where(v => v.Subject == GamificationSubject.OfActor(actorId)).ToList());

    public Task<IReadOnlyList<AttendedVisit>> GetOwnedByActorAsync(PlatformActorId actorId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<AttendedVisit>>(Store.Where(v => v.Owner == RewardOwner.Practitioner(actorId)).ToList());

    public Task<bool> ExistsBySourceAsync(TenantId? tenantId, GamificationSubject subject, string source, CancellationToken ct)
        => Task.FromResult(Store.Any(v => v.TenantId == tenantId && v.Subject == subject && v.Source == source));

    public Task AddAsync(AttendedVisit visit, CancellationToken ct) { Store.Add(visit); return Task.CompletedTask; }

    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

internal sealed class InMemoryAchievementRepository : IAchievementRepository
{
    public readonly List<Achievement> Store = [];

    public Task<Achievement?> FindAsync(TenantId? tenantId, GamificationSubject subject, AchievementType type, CancellationToken ct)
        => Task.FromResult(Store.FirstOrDefault(a => a.TenantId == tenantId && a.Subject == subject && a.Type == type));

    public Task<IReadOnlyList<Achievement>> GetBySubjectAsync(TenantId? tenantId, GamificationSubject subject, int skip, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Achievement>>(Store.Where(a => a.TenantId == tenantId && a.Subject == subject).Skip(skip).Take(take).ToList());

    public Task<IReadOnlyList<Achievement>> GetUnlockedInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Achievement>>([]);

    public Task<int> CountBySubjectAsync(TenantId? tenantId, GamificationSubject subject, CancellationToken ct)
        => Task.FromResult(Store.Count(a => a.TenantId == tenantId && a.Subject == subject));

    public Task<IReadOnlyList<Achievement>> GetHeldByActorAsync(PlatformActorId actorId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Achievement>>(Store.Where(a => a.Subject == GamificationSubject.OfActor(actorId)).ToList());

    public Task AddAsync(Achievement achievement, CancellationToken ct) { Store.Add(achievement); return Task.CompletedTask; }

    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

// DEC-403 — the studio's clock of the weeks of a streak.
internal sealed class TestStreakZone : IStreakTimeZone
{
    public static readonly TimeZoneInfo Kyiv = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");

    public TimeZoneInfo Zone => Kyiv;
}

internal sealed class FixedTime(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}
