// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Gamification.Infrastructure.Persistence;

public sealed class AchievementRepository : IAchievementRepository
{
    private readonly GamificationDbContext _db;

    public AchievementRepository(GamificationDbContext db) => _db = db;

    // Every read by subject matches the tenant, the subject's Kind AND its Id (ADR-0019): a ClientId and a
    // PlatformActorId share one Guid column, so the Id alone would let a client read an actor's rows.
    public Task<Achievement?> FindAsync(TenantId? tenantId, GamificationSubject subject, AchievementType type, CancellationToken cancellationToken)
        => _db.Achievements.FirstOrDefaultAsync(
            a => a.TenantId == tenantId && a.SubjectKind == subject.Kind && a.SubjectId == subject.Id && a.Type == type, cancellationToken);

    public async Task<IReadOnlyList<Achievement>> GetBySubjectAsync(TenantId? tenantId, GamificationSubject subject, int skip, int take, CancellationToken cancellationToken)
        => await _db.Achievements
            .Where(a => a.TenantId == tenantId && a.SubjectKind == subject.Kind && a.SubjectId == subject.Id)
            .OrderBy(a => a.Id).Skip(skip).Take(take).ToListAsync(cancellationToken);

    // IsUnlocked is filtered on rather than assumed: today an Achievement is created and unlocked in the
    // same transaction (UnlockAchievementHandler), so every persisted row is unlocked and the predicate is
    // a no-op — but the aggregate permits a locked instance (Achievement.Create leaves it locked), and a
    // future "seed the locked set" policy would silently flood this cell with rows that have no UnlockedAt
    // and therefore no place on a time axis. The filter costs nothing and keeps the cell's premise true.
    public async Task<IReadOnlyList<Achievement>> GetUnlockedInWindowAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => await _db.Achievements
            .Where(a => a.TenantId == tenantId
                && a.IsUnlocked
                && a.UnlockedAt >= from
                && a.UnlockedAt <= to)
            .OrderByDescending(a => a.UnlockedAt)
            .ToListAsync(cancellationToken);

    public Task<int> CountBySubjectAsync(TenantId? tenantId, GamificationSubject subject, CancellationToken cancellationToken)
        => _db.Achievements.CountAsync(
            a => a.TenantId == tenantId && a.SubjectKind == subject.Kind && a.SubjectId == subject.Id, cancellationToken);

    public async Task<IReadOnlyList<Achievement>> GetHeldByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => await _db.Achievements
            .Where(a => a.SubjectKind == GamificationSubjectKind.PlatformActor && a.SubjectId == actorId.Value)
            .ToListAsync(cancellationToken);

    public Task AddAsync(Achievement achievement, CancellationToken cancellationToken)
    {
        _db.Achievements.Add(achievement);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => GamificationSave.SaveAsync(_db, cancellationToken);
}
