// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Queries;

public interface IAchievementRepository
{
    Task<Achievement?> FindAsync(TenantId tenantId, AchievementClientId clientId, AchievementType type, CancellationToken cancellationToken);
    Task<IReadOnlyList<Achievement>> GetByClientAsync(TenantId tenantId, AchievementClientId clientId, int skip, int take, CancellationToken cancellationToken);

    // The «Досягнення» cell's window (#2506): every achievement unlocked tenant-wide in [from, to],
    // newest first. Bounded by time rather than paged — page-canon §6's date-window law.
    Task<IReadOnlyList<Achievement>> GetUnlockedInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
    Task<int> CountByClientAsync(TenantId tenantId, AchievementClientId clientId, CancellationToken cancellationToken);
    Task AddAsync(Achievement achievement, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
