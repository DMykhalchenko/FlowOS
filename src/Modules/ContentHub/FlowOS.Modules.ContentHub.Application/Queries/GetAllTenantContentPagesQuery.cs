// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.ContentHub.Application.Queries;

// The read behind the «Сторінки» feed cell (#2510, epic #2473): every page of the tenant, newest-updated
// first, UNPAGED. The cell has no date window because a page is a document rather than an event — what
// bounds it is the tenant's page set, which is small by nature (page-canon §6 requires a non-time-shaped
// cell to declare exactly this). The paged GetTenantContentPagesQuery survives for callers that genuinely
// page (the platform-content surfaces).
public sealed record GetAllTenantContentPagesQuery(TenantId TenantId);

public sealed class GetAllTenantContentPagesQueryHandler
{
    private readonly IContentPageRepository _repository;

    public GetAllTenantContentPagesQueryHandler(IContentPageRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<ContentPageListItemDto>> HandleAsync(
        GetAllTenantContentPagesQuery query, CancellationToken cancellationToken)
    {
        var pages = await _repository.GetAllByTenantAsync(query.TenantId, cancellationToken).ConfigureAwait(false);
        return pages.Select(ContentPageListItemDto.From).ToList();
    }
}
