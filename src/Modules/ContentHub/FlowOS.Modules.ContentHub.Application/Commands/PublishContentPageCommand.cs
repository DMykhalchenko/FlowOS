// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Application.Commands;

public sealed record PublishContentPageCommand(TenantId TenantId, ContentPageId PageId);

public sealed class PublishContentPageHandler
{
    private readonly IContentPageRepository _repository;
    public PublishContentPageHandler(IContentPageRepository repository) => _repository = repository;

    public async Task<ContentPageDto> HandleAsync(PublishContentPageCommand command, CancellationToken cancellationToken)
    {
        var page = await _repository.FindAsync(command.TenantId, command.PageId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("content.page_not_found");

        page.Publish(DateTimeOffset.UtcNow);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ContentPageDto.From(page);
    }
}
