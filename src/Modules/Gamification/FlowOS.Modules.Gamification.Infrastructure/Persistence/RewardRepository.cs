// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Gamification.Infrastructure.Persistence;

public sealed class RewardRepository : IRewardRepository
{
    private readonly GamificationDbContext _db;

    public RewardRepository(GamificationDbContext db) => _db = db;

    public Task<Reward?> FindAsync(TenantId? tenantId, RewardId rewardId, CancellationToken cancellationToken)
        => _db.Rewards.FirstOrDefaultAsync(r => r.TenantId == tenantId && r.Id == rewardId, cancellationToken);

    public async Task<IReadOnlyList<Reward>> GetActiveAsync(TenantId tenantId, CancellationToken cancellationToken)
        => await _db.Rewards
            .Where(r => r.TenantId == tenantId && r.IsActive)
            .OrderBy(r => r.PointCost)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Reward>> GetOwnedByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => await _db.Rewards
            .Where(r => r.OwnerKind == RewardOwnerKind.Practitioner && r.OwnerId == actorId.Value)
            .ToListAsync(cancellationToken);

    public Task AddAsync(Reward reward, CancellationToken cancellationToken)
    {
        _db.Rewards.Add(reward);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
