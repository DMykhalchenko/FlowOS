// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Application.Queries;

public sealed record GetPlatformContentPageQuery(PlatformActorId ActorId, ContentPageId Id);

public sealed class GetPlatformContentPageQueryHandler
{
    private readonly IPlatformContentPageRepository _repository;
    public GetPlatformContentPageQueryHandler(IPlatformContentPageRepository repository) => _repository = repository;

    public async Task<ContentPageDto?> HandleAsync(GetPlatformContentPageQuery query, CancellationToken ct)
    {
        var page = await _repository.FindAsync(query.ActorId, query.Id, ct).ConfigureAwait(false);
        return page is null ? null : ContentPageDto.From(page);
    }
}
