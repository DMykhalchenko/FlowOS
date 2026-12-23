// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Application.Commands;

public sealed record CreatePlatformContentPageCommand(PlatformActorId ActorId, string Slug, string Title);

public sealed class CreatePlatformContentPageHandler
{
    private readonly IPlatformContentPageRepository _repository;
    private readonly TimeProvider _clock;

    public CreatePlatformContentPageHandler(IPlatformContentPageRepository repository, TimeProvider clock)
    {
        _repository = repository;
        _clock = clock;
    }

    public async Task<ContentPageDto> HandleAsync(CreatePlatformContentPageCommand command, CancellationToken ct)
    {
        var slug = Slug.Create(command.Slug);
        if (await _repository.SlugExistsAsync(command.ActorId, slug, ct).ConfigureAwait(false))
            throw new InvalidOperationException("content.slug_taken");

        var page = PlatformContentPage.Create(command.ActorId, slug, command.Title, _clock.GetUtcNow());

        await _repository.AddAsync(page, ct).ConfigureAwait(false);
        await _repository.SaveChangesAsync(ct).ConfigureAwait(false);
        return ContentPageDto.From(page);
    }
}
