// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Application.Commands;

public sealed record ArchiveContentPageCommand(TenantId TenantId, ContentPageId PageId);

public sealed class ArchiveContentPageHandler
{
    private readonly IContentPageRepository _repository;
    private readonly TimeProvider _clock;

    public ArchiveContentPageHandler(IContentPageRepository repository, TimeProvider clock)
    {
        _repository = repository;
        _clock = clock;
    }

    public async Task<ContentPageDto> HandleAsync(ArchiveContentPageCommand command, CancellationToken cancellationToken)
    {
        var page = await _repository.FindAsync(command.TenantId, command.PageId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("content.page_not_found");

        page.Archive(_clock.GetUtcNow());
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ContentPageDto.From(page);
    }
}
