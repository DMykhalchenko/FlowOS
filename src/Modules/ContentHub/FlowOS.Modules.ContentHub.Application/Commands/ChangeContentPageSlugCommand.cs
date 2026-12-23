// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Application.Commands;

public sealed record ChangeContentPageSlugCommand(TenantId TenantId, ContentPageId PageId, string NewSlug);

public sealed class ChangeContentPageSlugHandler
{
    private readonly IContentPageRepository _repository;
    private readonly TimeProvider _clock;

    public ChangeContentPageSlugHandler(IContentPageRepository repository, TimeProvider clock)
    {
        _repository = repository;
        _clock = clock;
    }

    public async Task<ContentPageDto> HandleAsync(ChangeContentPageSlugCommand command, CancellationToken cancellationToken)
    {
        var page = await _repository.FindAsync(command.TenantId, command.PageId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("content.page_not_found");

        var newSlug = Slug.Create(command.NewSlug);
        if (newSlug != page.Slug
            && await _repository.SlugExistsAsync(command.TenantId, newSlug, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException("content.slug_taken");

        page.ChangeSlug(newSlug, _clock.GetUtcNow());
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ContentPageDto.From(page);
    }
}
