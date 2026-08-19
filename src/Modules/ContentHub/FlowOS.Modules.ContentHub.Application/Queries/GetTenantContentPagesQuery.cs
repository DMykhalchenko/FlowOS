// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Domain.Aggregates;

namespace FlowOS.Modules.ContentHub.Application.Queries;

public sealed record GetTenantContentPagesQuery(
    TenantId TenantId,
    ContentPageStatus? StatusFilter,
    PageRequest Page);

public sealed class GetTenantContentPagesQueryHandler
{
    private readonly IContentPageRepository _repository;
    public GetTenantContentPagesQueryHandler(IContentPageRepository repository) => _repository = repository;

    public async Task<PagedResult<ContentPageListItemDto>> HandleAsync(
        GetTenantContentPagesQuery query, CancellationToken cancellationToken)
    {
        var (items, total) = await _repository
            .GetPagedAsync(query.TenantId, query.StatusFilter, query.Page, cancellationToken)
            .ConfigureAwait(false);

        var dtos = items.Select(ContentPageListItemDto.From).ToList();
        return PagedResult<ContentPageListItemDto>.From(dtos, total, query.Page);
    }
}
