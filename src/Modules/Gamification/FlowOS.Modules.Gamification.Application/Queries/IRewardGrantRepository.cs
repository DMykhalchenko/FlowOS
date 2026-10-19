// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Queries;

public interface IRewardGrantRepository
{
    Task<bool> ExistsBySourceAsync(TenantId? tenantId, GamificationSubject subject, string source, CancellationToken cancellationToken);

    // The subject's grants whose source starts with any of the prefixes (tenant, Kind AND Id), so a withdrawal can find what an enrollment gave.
    Task<IReadOnlyList<RewardGrant>> GetBySourcePrefixesAsync(
        TenantId? tenantId, GamificationSubject subject, IReadOnlyList<string> prefixes, CancellationToken cancellationToken);

    // Every grant whose subject is this platform actor (Kind = PlatformActor AND Id), for the account merge (DEC-137 §4).
    Task<IReadOnlyList<RewardGrant>> GetHeldByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    Task AddAsync(RewardGrant grant, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
