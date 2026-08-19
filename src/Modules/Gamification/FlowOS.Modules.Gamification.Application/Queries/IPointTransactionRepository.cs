// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Queries;

public interface IPointTransactionRepository
{
    Task<bool> ExistsBySourceAsync(TenantId tenantId, string source, CancellationToken cancellationToken);
    Task<int> GetBalanceAsync(TenantId tenantId, AchievementClientId clientId, CancellationToken cancellationToken);
    Task<IReadOnlyList<LeaderboardEntryDto>> GetLeaderboardAsync(TenantId tenantId, int topN, CancellationToken cancellationToken);
    Task AddAsync(PointTransaction transaction, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
