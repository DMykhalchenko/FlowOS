// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Queries;

public interface IRewardRepository
{
    // A null tenant finds a teacher's reward; a tenant finds a studio's. The two scopes never overlap.
    Task<Reward?> FindAsync(TenantId? tenantId, RewardId rewardId, CancellationToken cancellationToken);

    // The studio's own active rewards. A teacher's list arrives with the owner's rules (#7397).
    Task<IReadOnlyList<Reward>> GetActiveAsync(TenantId tenantId, CancellationToken cancellationToken);

    // Every reward this teacher owns (OwnerKind = Practitioner AND OwnerId), for the account merge (DEC-137 §4).
    Task<IReadOnlyList<Reward>> GetOwnedByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    Task AddAsync(Reward reward, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
