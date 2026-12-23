// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Application.Commands;

public sealed record CreateContentPageCommand(
    TenantId TenantId,
    string Slug,
    string Title,
    IReadOnlyList<ContentBlockRequest> Blocks);

public sealed class CreateContentPageHandler
{
    private readonly IContentPageRepository _repository;
    private readonly TimeProvider _clock;

    public CreateContentPageHandler(IContentPageRepository repository, TimeProvider clock)
    {
        _repository = repository;
        _clock = clock;
    }

    public async Task<ContentPageDto> HandleAsync(CreateContentPageCommand command, CancellationToken cancellationToken)
    {
        var slug = Slug.Create(command.Slug);
        if (await _repository.SlugExistsAsync(command.TenantId, slug, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException("content.slug_taken");

        var blocks = command.Blocks.Select(r => r.ToBlock()).ToList();
        var page = ContentPage.Create(command.TenantId, slug, command.Title, blocks, _clock.GetUtcNow());

        await _repository.AddAsync(page, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ContentPageDto.From(page);
    }
}
