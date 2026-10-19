// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Queries;

// Every read by subject matches the tenant, the subject's Kind AND its Id: a CRM ClientId and a
// PlatformActorId share one Guid column (ADR-0019), so a Guid alone never names a subject.
public interface IAchievementRepository
{
    Task<Achievement?> FindAsync(TenantId? tenantId, GamificationSubject subject, AchievementType type, CancellationToken cancellationToken);

    Task<IReadOnlyList<Achievement>> GetBySubjectAsync(TenantId? tenantId, GamificationSubject subject, int skip, int take, CancellationToken cancellationToken);

    // The «Досягнення» cell's window (#2506): every achievement unlocked tenant-wide in [from, to],
    // newest first. Bounded by time rather than paged — page-canon §6's date-window law.
    Task<IReadOnlyList<Achievement>> GetUnlockedInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    Task<int> CountBySubjectAsync(TenantId? tenantId, GamificationSubject subject, CancellationToken cancellationToken);

    // Every row whose subject is this platform actor (Kind = PlatformActor AND Id), for the account merge (DEC-137 §4).
    Task<IReadOnlyList<Achievement>> GetHeldByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    Task AddAsync(Achievement achievement, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
