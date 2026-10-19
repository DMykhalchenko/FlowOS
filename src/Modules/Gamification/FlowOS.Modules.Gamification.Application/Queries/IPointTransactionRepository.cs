// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Queries;

public interface IPointTransactionRepository
{
    // Idempotency is per (tenant, subject, source) since DEC-154 item 3: a null tenant cannot tell two owners apart.
    Task<bool> ExistsBySourceAsync(TenantId? tenantId, GamificationSubject subject, string source, CancellationToken cancellationToken);

    Task<int> GetBalanceAsync(TenantId? tenantId, GamificationSubject subject, CancellationToken cancellationToken);

    // The subject's entries whose source starts with any of the prefixes — the awards one learning-plan enrollment
    // raised, so a withdrawal can reverse them (#6571). Matches the tenant, the subject's Kind AND its Id.
    Task<IReadOnlyList<PointTransaction>> GetBySourcePrefixesAsync(
        TenantId? tenantId, GamificationSubject subject, IReadOnlyList<string> prefixes, CancellationToken cancellationToken);

    // Every entry whose subject is this platform actor (Kind = PlatformActor AND Id), for the account merge (DEC-137 §4).
    Task<IReadOnlyList<PointTransaction>> GetHeldByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    Task<IReadOnlyList<LeaderboardEntryDto>> GetLeaderboardAsync(TenantId tenantId, int topN, CancellationToken cancellationToken);

    Task AddAsync(PointTransaction transaction, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
