// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Application.Queries;

public sealed record GetContentPageQuery(TenantId TenantId, ContentPageId PageId);

public sealed class GetContentPageQueryHandler
{
    private readonly IContentPageRepository _repository;
    public GetContentPageQueryHandler(IContentPageRepository repository) => _repository = repository;

    public async Task<ContentPageDto?> HandleAsync(GetContentPageQuery query, CancellationToken cancellationToken)
    {
        var page = await _repository.FindAsync(query.TenantId, query.PageId, cancellationToken).ConfigureAwait(false);
        return page is null ? null : ContentPageDto.From(page);
    }
}
