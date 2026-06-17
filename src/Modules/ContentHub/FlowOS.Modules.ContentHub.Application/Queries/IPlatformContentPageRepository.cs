using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Application.Queries;

public interface IPlatformContentPageRepository
{
    Task<PlatformContentPage?> FindAsync(PlatformActorId actorId, ContentPageId id, CancellationToken ct);
    Task<PlatformContentPage?> FindBySlugAsync(PlatformActorId actorId, Slug slug, CancellationToken ct);
    Task<bool> SlugExistsAsync(PlatformActorId actorId, Slug slug, CancellationToken ct);
    Task AddAsync(PlatformContentPage page, CancellationToken ct);
    Task<PagedResult<ContentPageListItemDto>> GetPagedAsync(PlatformActorId actorId, ContentPageStatus? status, PageRequest page, CancellationToken ct);
    Task SaveChangesAsync(CancellationToken ct);
}
