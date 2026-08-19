// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Application.Commands;

public sealed record UnpublishPlatformContentPageCommand(PlatformActorId ActorId, ContentPageId Id);

public sealed class UnpublishPlatformContentPageHandler
{
    private readonly IPlatformContentPageRepository _repository;
    public UnpublishPlatformContentPageHandler(IPlatformContentPageRepository repository) => _repository = repository;

    public async Task<ContentPageDto> HandleAsync(UnpublishPlatformContentPageCommand command, CancellationToken ct)
    {
        var page = await _repository.FindAsync(command.ActorId, command.Id, ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException("content.not_found");

        page.Unpublish(DateTimeOffset.UtcNow);

        await _repository.SaveChangesAsync(ct).ConfigureAwait(false);
        return ContentPageDto.From(page);
    }
}
