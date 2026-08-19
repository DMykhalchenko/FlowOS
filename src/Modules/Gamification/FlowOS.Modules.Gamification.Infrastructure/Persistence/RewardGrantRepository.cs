// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Gamification.Infrastructure.Persistence;

public sealed class RewardGrantRepository : IRewardGrantRepository
{
    private readonly GamificationDbContext _db;
    public RewardGrantRepository(GamificationDbContext db) => _db = db;

    public Task<bool> ExistsBySourceAsync(TenantId tenantId, string source, CancellationToken cancellationToken)
        => _db.RewardGrants.AnyAsync(g => g.TenantId == tenantId && g.Source == source, cancellationToken);

    public Task AddAsync(RewardGrant grant, CancellationToken cancellationToken)
    {
        _db.RewardGrants.Add(grant);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
