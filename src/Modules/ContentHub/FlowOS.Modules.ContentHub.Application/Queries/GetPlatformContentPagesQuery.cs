// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Domain.Aggregates;

namespace FlowOS.Modules.ContentHub.Application.Queries;

public sealed record GetPlatformContentPagesQuery(PlatformActorId ActorId, ContentPageStatus? StatusFilter, PageRequest Page);

public sealed class GetPlatformContentPagesQueryHandler
{
    private readonly IPlatformContentPageRepository _repository;
    public GetPlatformContentPagesQueryHandler(IPlatformContentPageRepository repository) => _repository = repository;

    public Task<PagedResult<ContentPageListItemDto>> HandleAsync(
        GetPlatformContentPagesQuery query, CancellationToken ct)
        => _repository.GetPagedAsync(query.ActorId, query.StatusFilter, query.Page, ct);
}
