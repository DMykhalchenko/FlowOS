// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Application.Commands;

public sealed record ArchivePlatformContentPageCommand(PlatformActorId ActorId, ContentPageId Id);

public sealed class ArchivePlatformContentPageHandler
{
    private readonly IPlatformContentPageRepository _repository;
    public ArchivePlatformContentPageHandler(IPlatformContentPageRepository repository) => _repository = repository;

    public async Task<ContentPageDto> HandleAsync(ArchivePlatformContentPageCommand command, CancellationToken ct)
    {
        var page = await _repository.FindAsync(command.ActorId, command.Id, ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException("content.not_found");

        page.Archive(DateTimeOffset.UtcNow);

        await _repository.SaveChangesAsync(ct).ConfigureAwait(false);
        return ContentPageDto.From(page);
    }
}
