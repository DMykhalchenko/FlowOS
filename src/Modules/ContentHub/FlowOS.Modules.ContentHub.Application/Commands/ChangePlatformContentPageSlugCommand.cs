// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Application.Commands;

public sealed record ChangePlatformContentPageSlugCommand(PlatformActorId ActorId, ContentPageId Id, string NewSlug);

public sealed class ChangePlatformContentPageSlugHandler
{
    private readonly IPlatformContentPageRepository _repository;
    public ChangePlatformContentPageSlugHandler(IPlatformContentPageRepository repository) => _repository = repository;

    public async Task<ContentPageDto> HandleAsync(ChangePlatformContentPageSlugCommand command, CancellationToken ct)
    {
        var page = await _repository.FindAsync(command.ActorId, command.Id, ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException("content.not_found");

        var newSlug = Slug.Create(command.NewSlug);
        if (newSlug != page.Slug && await _repository.SlugExistsAsync(command.ActorId, newSlug, ct).ConfigureAwait(false))
            throw new InvalidOperationException("content.slug_taken");

        page.ChangeSlug(newSlug, DateTimeOffset.UtcNow);

        await _repository.SaveChangesAsync(ct).ConfigureAwait(false);
        return ContentPageDto.From(page);
    }
}
