// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Queries;

public interface IRewardRepository
{
    Task<Reward?> FindAsync(TenantId tenantId, RewardId rewardId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Reward>> GetActiveAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task AddAsync(Reward reward, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
