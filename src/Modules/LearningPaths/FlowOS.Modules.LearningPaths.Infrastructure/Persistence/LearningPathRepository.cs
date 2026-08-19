// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.LearningPaths.Infrastructure.Persistence;

public sealed class LearningPathRepository : ILearningPathRepository
{
    private readonly LearningPathsDbContext _db;
    public LearningPathRepository(LearningPathsDbContext db) => _db = db;

    public Task<LearningPath?> FindAsync(LearningPathId id, TenantId tenantId, CancellationToken cancellationToken)
        => _db.LearningPaths
             .Include(p => p.Steps)
             .FirstOrDefaultAsync(p => p.Id == id && p.TenantId == tenantId, cancellationToken);

    public Task<LearningPath?> FindBySlugAsync(TenantId tenantId, string slug, CancellationToken cancellationToken)
        => _db.LearningPaths
             .Include(p => p.Steps)
             .FirstOrDefaultAsync(p => p.TenantId == tenantId && p.Slug == slug, cancellationToken);

    public Task<bool> SlugExistsAsync(TenantId tenantId, string slug, CancellationToken cancellationToken)
        => _db.LearningPaths.AnyAsync(p => p.TenantId == tenantId && p.Slug == slug, cancellationToken);

    public async Task<(IReadOnlyList<LearningPath> Items, int Total)> GetPagedAsync(
        TenantId tenantId, LearningPathStatus? statusFilter, PageRequest page, CancellationToken cancellationToken)
    {
        var query = _db.LearningPaths.Include(p => p.Steps).Where(p => p.TenantId == tenantId);
        if (statusFilter.HasValue)
            query = query.Where(p => p.Status == statusFilter.Value);

        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var items = await query
            .OrderByDescending(p => p.UpdatedAt)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return (items, total);
    }

    public Task AddAsync(LearningPath path, CancellationToken cancellationToken)
    {
        _db.LearningPaths.Add(path);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
