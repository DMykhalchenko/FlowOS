// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Queries;

// DEC-146 (item 5 is DEC-154's) — every read is scoped by the plan's OWNER (Kind AND Id), never by a tenant: a teacher plan
// has none, and a studio plan's owner id IS its tenant, so a studio caller passes PlanOwner.Studio(tenant).
public interface ILearningPathRepository
{
    Task<LearningPath?> FindAsync(LearningPathId id, PlanOwner owner, CancellationToken cancellationToken);
    Task<LearningPath?> FindBySlugAsync(PlanOwner owner, string slug, CancellationToken cancellationToken);
    Task<bool> SlugExistsAsync(PlanOwner owner, string slug, CancellationToken cancellationToken);
    Task<(IReadOnlyList<LearningPath> Items, int Total)> GetPagedAsync(
        PlanOwner owner, LearningPathStatus? statusFilter, PageRequest page, CancellationToken cancellationToken);
    // Every plan an owner holds, any status, unpaged — the account-merge step (#6305) moves them all.
    Task<IReadOnlyList<LearningPath>> GetAllByOwnerAsync(PlanOwner owner, CancellationToken cancellationToken);
    Task AddAsync(LearningPath path, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
