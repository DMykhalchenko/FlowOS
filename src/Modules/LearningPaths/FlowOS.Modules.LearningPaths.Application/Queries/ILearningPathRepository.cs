// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Queries;

public interface ILearningPathRepository
{
    Task<LearningPath?> FindAsync(LearningPathId id, TenantId tenantId, CancellationToken cancellationToken);
    Task<LearningPath?> FindBySlugAsync(TenantId tenantId, string slug, CancellationToken cancellationToken);
    Task<bool> SlugExistsAsync(TenantId tenantId, string slug, CancellationToken cancellationToken);
    Task<(IReadOnlyList<LearningPath> Items, int Total)> GetPagedAsync(
        TenantId tenantId, LearningPathStatus? statusFilter, PageRequest page, CancellationToken cancellationToken);
    Task AddAsync(LearningPath path, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
