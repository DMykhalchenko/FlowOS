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

    public async Task<PagedResult<ContentPageListItemDto>> GetPagedAsync(
        PlatformActorId actorId, ContentPageStatus? statusFilter, PageRequest page, CancellationToken ct)
    {
        var query = _db.PlatformContentPages.Where(p => p.ActorId == actorId);
        if (statusFilter is { } status)
            query = query.Where(p => p.Status == status);

        var total = await query.CountAsync(ct).ConfigureAwait(false);
        var items = await query
            .OrderByDescending(p => p.UpdatedAt)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var dtos = items.Select(ContentPageListItemDto.From).ToList();
        return PagedResult<ContentPageListItemDto>.From(dtos, total, page);
    }

    public Task AddAsync(PlatformContentPage page, CancellationToken ct)
    {
        _db.PlatformContentPages.Add(page);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken ct) => _db.SaveChangesAsync(ct);
}
