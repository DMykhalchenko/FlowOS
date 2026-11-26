// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.LearningPaths.Infrastructure.Persistence;

public sealed class LearningPathRepository : ILearningPathRepository
{
    private readonly LearningPathsDbContext _db;
    public LearningPathRepository(LearningPathsDbContext db) => _db = db;

    public Task<LearningPath?> FindAsync(LearningPathId id, PlanOwner owner, CancellationToken cancellationToken)
        => _db.LearningPaths
             .Include(p => p.Steps)
             .FirstOrDefaultAsync(p => p.Id == id && p.OwnerKind == owner.Kind && p.OwnerId == owner.Id, cancellationToken);

    public Task<LearningPath?> FindBySlugAsync(PlanOwner owner, string slug, CancellationToken cancellationToken)
        => _db.LearningPaths
             .Include(p => p.Steps)
             .FirstOrDefaultAsync(p => p.OwnerKind == owner.Kind && p.OwnerId == owner.Id && p.Slug == slug, cancellationToken);

    public Task<bool> SlugExistsAsync(PlanOwner owner, string slug, CancellationToken cancellationToken)
        => _db.LearningPaths.AnyAsync(p => p.OwnerKind == owner.Kind && p.OwnerId == owner.Id && p.Slug == slug, cancellationToken);

    public async Task<(IReadOnlyList<LearningPath> Items, int Total)> GetPagedAsync(
        PlanOwner owner, LearningPathStatus? statusFilter, PageRequest page, CancellationToken cancellationToken)
    {
        var query = _db.LearningPaths.Include(p => p.Steps).Where(p => p.OwnerKind == owner.Kind && p.OwnerId == owner.Id);
        if (statusFilter.HasValue)
            query = query.Where(p => p.Status == statusFilter.Value);

        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var items = await query
            // #11449 — a draft above, then the newest edit, the id last (docs/ui/pages/me/feed/spec.md «Навчання»): paging on UpdatedAt alone drops or repeats rows.
            .OrderBy(p => p.Status == LearningPathStatus.Draft ? 0 : 1)
            .ThenByDescending(p => p.UpdatedAt)
            .ThenBy(p => p.Id)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return (items, total);
    }

    public async Task<IReadOnlyList<LearningPath>> GetAllByOwnerAsync(PlanOwner owner, CancellationToken cancellationToken)
        => await _db.LearningPaths
             .Include(p => p.Steps)
             .Where(p => p.OwnerKind == owner.Kind && p.OwnerId == owner.Id)
             .ToListAsync(cancellationToken)
             .ConfigureAwait(false);

    public Task AddAsync(LearningPath path, CancellationToken cancellationToken)
    {
        _db.LearningPaths.Add(path);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => LearningPathsSave.SaveAsync(_db, cancellationToken);
}
