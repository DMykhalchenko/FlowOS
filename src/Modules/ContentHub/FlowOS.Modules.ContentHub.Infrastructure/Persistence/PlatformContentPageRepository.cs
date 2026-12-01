// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.ContentHub.Infrastructure.Persistence;

public sealed class PlatformContentPageRepository : IPlatformContentPageRepository
{
    private readonly ContentHubPlatformDbContext _db;
    public PlatformContentPageRepository(ContentHubPlatformDbContext db) => _db = db;

    public Task<PlatformContentPage?> FindAsync(PlatformActorId actorId, ContentPageId id, CancellationToken ct)
        => _db.PlatformContentPages
              .Include(p => p.Blocks)
              .FirstOrDefaultAsync(p => p.ActorId == actorId && p.Id == id, ct);

    public Task<PlatformContentPage?> FindBySlugAsync(PlatformActorId actorId, Slug slug, CancellationToken ct)
        => _db.PlatformContentPages
              .Include(p => p.Blocks)
              .FirstOrDefaultAsync(p => p.ActorId == actorId && p.Slug == slug, ct);

    public Task<bool> SlugExistsAsync(PlatformActorId actorId, Slug slug, CancellationToken ct)
        => _db.PlatformContentPages.AnyAsync(p => p.ActorId == actorId && p.Slug == slug, ct);

    public async Task<IReadOnlyList<PublishedPlatformContentPageRef>> ListPublishedPagesAsync(CancellationToken ct)
    {
        // `Slug` is converter-mapped; project the property, read `.Value` in memory. See the twin on
        // ContentPageRepository and the #3658 note in SitemapEndpoints for what happens otherwise.
        var rows = await _db.PlatformContentPages
            .Where(p => p.Status == ContentPageStatus.Published)
            .Select(p => new { p.ActorId, p.Slug, p.UpdatedAt })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return rows
            .Where(row => !string.IsNullOrWhiteSpace(row.Slug.Value))
            .Select(row => new PublishedPlatformContentPageRef(row.ActorId, row.Slug.Value, row.UpdatedAt))
            .ToList();
    }

    public async Task<PagedResult<ContentPageListItemDto>> GetPagedAsync(
        PlatformActorId actorId, ContentPageStatus? statusFilter, PageRequest page, CancellationToken ct)
    {
        var query = _db.PlatformContentPages.Where(p => p.ActorId == actorId);
        if (statusFilter is { } status)
            query = query.Where(p => p.Status == status);

        var total = await query.CountAsync(ct).ConfigureAwait(false);
        // #11449 — a draft above, then the newest edit, the id last (see ContentPageRepository.GetPagedAsync).
        var items = await query
            .OrderBy(p => p.Status == ContentPageStatus.Draft ? 0 : 1)
            .ThenByDescending(p => p.UpdatedAt)
            .ThenBy(p => p.Id)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var dtos = items.Select(ContentPageListItemDto.From).ToList();
        return PagedResult<ContentPageListItemDto>.From(dtos, total, page);
    }

    public async Task<IReadOnlyList<PlatformContentPage>> GetPublishedWithBlocksAsync(PlatformActorId actorId, int take, CancellationToken ct)
        => await _db.PlatformContentPages
            .Include(p => p.Blocks)
            .Where(p => p.ActorId == actorId && p.Status == ContentPageStatus.Published)
            .OrderByDescending(p => p.UpdatedAt)
            .ThenBy(p => p.Id)
            .Take(take)
            .ToListAsync(ct)
            .ConfigureAwait(false);

    public Task AddAsync(PlatformContentPage page, CancellationToken ct)
    {
        _db.PlatformContentPages.Add(page);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken ct) => _db.SaveChangesAsync(ct);
}
