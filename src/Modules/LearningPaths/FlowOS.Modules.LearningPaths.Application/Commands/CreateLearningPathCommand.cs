// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;

namespace FlowOS.Modules.LearningPaths.Application.Commands;

public sealed record CreateLearningPathCommand(TenantId TenantId, string Slug, string Title);

public sealed class CreateLearningPathHandler
{
    private readonly ILearningPathRepository _repository;
    public CreateLearningPathHandler(ILearningPathRepository repository) => _repository = repository;

    public async Task<LearningPathListItemDto> HandleAsync(CreateLearningPathCommand command, CancellationToken cancellationToken)
    {
        var slug = command.Slug.Trim().ToLowerInvariant();
        if (await _repository.SlugExistsAsync(command.TenantId, slug, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException("learning_path.slug_taken");

        var path = LearningPath.Create(command.TenantId, slug, command.Title, DateTimeOffset.UtcNow);
        await _repository.AddAsync(path, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return LearningPathListItemDto.From(path);
    }
}
