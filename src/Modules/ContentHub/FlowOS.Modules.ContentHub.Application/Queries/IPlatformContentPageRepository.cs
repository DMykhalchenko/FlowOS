// SPDX-License-Identifier: Apache-2.0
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

    // D52-X36 — the twin of IContentPageRepository.GetPublishedWithBlocksAsync: the newest Published pages of the actor WITH their blocks.
    Task<IReadOnlyList<PlatformContentPage>> GetPublishedWithBlocksAsync(PlatformActorId actorId, int take, CancellationToken ct);

    // #3726 — every Published actor page, across all actors, for /sitemap.xml. See the twin on
    // IContentPageRepository for why this one read is not actor-scoped and why it is unpaged.
    Task<IReadOnlyList<PublishedPlatformContentPageRef>> ListPublishedPagesAsync(CancellationToken ct);
    Task SaveChangesAsync(CancellationToken ct);
}
