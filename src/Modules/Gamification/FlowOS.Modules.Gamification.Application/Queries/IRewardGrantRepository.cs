// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.Aggregates;

namespace FlowOS.Modules.Gamification.Application.Queries;

public interface IRewardGrantRepository
{
    Task<bool> ExistsBySourceAsync(TenantId tenantId, string source, CancellationToken cancellationToken);
    Task AddAsync(RewardGrant grant, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
