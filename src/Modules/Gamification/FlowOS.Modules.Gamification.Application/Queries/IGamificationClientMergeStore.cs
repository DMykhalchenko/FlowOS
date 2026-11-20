// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.Aggregates;

namespace FlowOS.Modules.Gamification.Application.Queries;

// Kept apart from the four repositories on purpose: a narrow interface for the host's merge of two clients (#7486) leaves every other implementer of them alone.
// Each read is the rows of ONE client in ONE tenant (a Client-kind subject only — ADR-0019: an actor sharing the Guid is not that person), tracked, so the caller moves
// them and saves. Whether the survivor already holds the same key is asked of the repositories that already answer it.
public interface IGamificationClientMergeStore
{
    Task<IReadOnlyList<Achievement>> GetAchievementsOfClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken);

    Task<IReadOnlyList<PointTransaction>> GetPointsOfClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken);

    Task<IReadOnlyList<RewardGrant>> GetGrantsOfClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken);

    Task<IReadOnlyList<AttendedVisit>> GetVisitsOfClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
