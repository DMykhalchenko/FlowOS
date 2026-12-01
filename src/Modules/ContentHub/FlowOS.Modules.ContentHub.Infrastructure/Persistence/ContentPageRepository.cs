// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.ContentHub.Infrastructure.Persistence;

public sealed class ContentPageRepository : IContentPageRepository
{
    private readonly ContentHubDbContext _db;
    public ContentPageRepository(ContentHubDbContext db) => _db = db;

    public Task<ContentPage?> FindAsync(TenantId tenantId, ContentPageId pageId, CancellationToken cancellationToken)
        => _db.ContentPages
              .Include(p => p.Blocks)
              .FirstOrDefaultAsync(p => p.TenantId == tenantId && p.Id == pageId, cancellationToken);

    public Task<ContentPage?> FindBySlugAsync(TenantId tenantId, Slug slug, CancellationToken cancellationToken)
        => _db.ContentPages
              .Include(p => p.Blocks)
              .FirstOrDefaultAsync(p => p.TenantId == tenantId && p.Slug == slug, cancellationToken);

    public Task<bool> SlugExistsAsync(TenantId tenantId, Slug slug, CancellationToken cancellationToken)
        => _db.ContentPages.AnyAsync(p => p.TenantId == tenantId && p.Slug == slug, cancellationToken);

    public async Task<(IReadOnlyList<ContentPage> Items, int TotalCount)> GetPagedAsync(
        TenantId tenantId, ContentPageStatus? statusFilter, PageRequest page, CancellationToken cancellationToken)
    {
        var query = _db.ContentPages.Where(p => p.TenantId == tenantId);
        if (statusFilter is { } status)
            query = query.Where(p => p.Status == status);

        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        // #11449 — a draft above, then the newest edit, the id last: paging on UpdatedAt alone drops or repeats the rows that share it.
        var items = await query
            .OrderBy(p => p.Status == ContentPageStatus.Draft ? 0 : 1)
            .ThenByDescending(p => p.UpdatedAt)
            .ThenBy(p => p.Id)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return (items, total);
    }

    public async Task<IReadOnlyList<ContentPage>> GetPublishedWithBlocksAsync(TenantId tenantId, int take, CancellationToken cancellationToken)
        => await _db.ContentPages
            .Include(p => p.Blocks)
            .Where(p => p.TenantId == tenantId && p.Status == ContentPageStatus.Published)
            .OrderByDescending(p => p.UpdatedAt)
            .ThenBy(p => p.Id)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<ContentPage>> GetAllByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
        => await _db.ContentPages
            .Where(p => p.TenantId == tenantId)
            .OrderBy(p => p.Status == ContentPageStatus.Draft ? 0 : 1)
            .ThenByDescending(p => p.UpdatedAt)
            .ThenBy(p => p.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlySet<TenantId>> ListTenantIdsWithPublishedPageAsync(IReadOnlyCollection<TenantId> candidateTenantIds, CancellationToken cancellationToken)
    {
        if (candidateTenantIds.Count == 0)
            return new HashSet<TenantId>();

        var ids = await _db.ContentPages
            .Where(p => candidateTenantIds.Contains(p.TenantId) && p.Status == ContentPageStatus.Published)
            .Select(p => p.TenantId)
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return ids.ToHashSet();
    }

    public async Task<IReadOnlyList<PublishedContentPageRef>> ListPublishedPagesAsync(CancellationToken cancellationToken)
    {
        // `Slug` is a value object mapped by a CONVERTER, so `p.Slug.Value` cannot be translated and the
        // provider throws — the exact defect that made /sitemap.xml answer 500 (#3658). The property
        // itself IS the column and projects fine; `.Value` is read in memory afterwards.
        var rows = await _db.ContentPages
            .Where(p => p.Status == ContentPageStatus.Published)
            .Select(p => new { p.TenantId, p.Slug, p.UpdatedAt })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows
            .Where(row => !string.IsNullOrWhiteSpace(row.Slug.Value))
            .Select(row => new PublishedContentPageRef(row.TenantId, row.Slug.Value, row.UpdatedAt))
            .ToList();
    }

    public Task AddAsync(ContentPage page, CancellationToken cancellationToken)
    {
        _db.ContentPages.Add(page);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
