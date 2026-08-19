// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Application.Queries;

public sealed record GetPublishedPageBySlugQuery(TenantId TenantId, Slug Slug);

public sealed class GetPublishedPageBySlugQueryHandler
{
    private readonly IContentPageRepository _repository;
    public GetPublishedPageBySlugQueryHandler(IContentPageRepository repository) => _repository = repository;

    public async Task<PublicContentPageDto?> HandleAsync(
        GetPublishedPageBySlugQuery query, CancellationToken cancellationToken)
    {
        var page = await _repository.FindBySlugAsync(query.TenantId, query.Slug, cancellationToken).ConfigureAwait(false);
        return page is { Status: ContentPageStatus.Published } ? PublicContentPageDto.From(page) : null;
    }
}
