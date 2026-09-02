// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Application.Commands;

public sealed record UpdateContentPageCommand(
    TenantId TenantId,
    ContentPageId PageId,
    string Title,
    IReadOnlyList<ContentBlockRequest> Blocks,
    string? MetaTitle,
    string? MetaDescription,
    string? OgImageUrl);

public sealed class UpdateContentPageHandler
{
    private readonly IContentPageRepository _repository;
    public UpdateContentPageHandler(IContentPageRepository repository) => _repository = repository;

    public async Task<ContentPageDto> HandleAsync(UpdateContentPageCommand command, CancellationToken cancellationToken)
    {
        var page = await _repository.FindAsync(command.TenantId, command.PageId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("content.page_not_found");

        var blocks = command.Blocks.Select(r => r.ToBlock()).ToList();
        var seo = SeoMetadata.Create(command.MetaTitle, command.MetaDescription, command.OgImageUrl);
        page.UpdateContent(command.Title, blocks, seo, DateTimeOffset.UtcNow);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ContentPageDto.From(page);
    }
}
