// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Application.Queries;

public sealed record GetPublishedPlatformPageBySlugQuery(PlatformActorId ActorId, string Slug);

public sealed class GetPublishedPlatformPageBySlugQueryHandler
{
    private readonly IPlatformContentPageRepository _repository;
    public GetPublishedPlatformPageBySlugQueryHandler(IPlatformContentPageRepository repository) => _repository = repository;

    public async Task<PublicContentPageDto?> HandleAsync(GetPublishedPlatformPageBySlugQuery query, CancellationToken ct)
    {
        var slug = Slug.Create(query.Slug);
        var page = await _repository.FindBySlugAsync(query.ActorId, slug, ct).ConfigureAwait(false);

        if (page is null || page.Status != ContentPageStatus.Published)
            return null;

        return PublicContentPageDto.From(page);
    }
}
