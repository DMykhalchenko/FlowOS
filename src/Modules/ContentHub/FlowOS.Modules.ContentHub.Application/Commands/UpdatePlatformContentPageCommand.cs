// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Application.Commands;

public sealed record UpdatePlatformContentPageCommand(
    PlatformActorId ActorId,
    ContentPageId Id,
    string Title,
    IReadOnlyList<ContentBlockRequest> Blocks,
    string? MetaTitle,
    string? MetaDescription,
    string? OgImageUrl);

public sealed class UpdatePlatformContentPageHandler
{
    private readonly IPlatformContentPageRepository _repository;
    public UpdatePlatformContentPageHandler(IPlatformContentPageRepository repository) => _repository = repository;

    public async Task<ContentPageDto> HandleAsync(UpdatePlatformContentPageCommand command, CancellationToken ct)
    {
        var page = await _repository.FindAsync(command.ActorId, command.Id, ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException("content.not_found");

        var blocks = command.Blocks.Select(r => r.ToBlock()).ToList();
        var seo = SeoMetadata.Create(command.MetaTitle, command.MetaDescription, command.OgImageUrl);
        page.UpdateContent(command.Title, blocks, seo, DateTimeOffset.UtcNow);

        await _repository.SaveChangesAsync(ct).ConfigureAwait(false);
        return ContentPageDto.From(page);
    }
}
