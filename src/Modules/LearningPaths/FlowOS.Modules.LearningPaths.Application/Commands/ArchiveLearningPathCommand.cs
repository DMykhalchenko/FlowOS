// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Commands;

public sealed record ArchiveLearningPathCommand(TenantId TenantId, LearningPathId PathId);

public sealed class ArchiveLearningPathHandler
{
    private readonly ILearningPathRepository _repository;
    public ArchiveLearningPathHandler(ILearningPathRepository repository) => _repository = repository;

    public async Task<LearningPathListItemDto> HandleAsync(ArchiveLearningPathCommand command, CancellationToken cancellationToken)
    {
        var path = await _repository.FindAsync(command.PathId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("learning_path.not_found");

        path.Archive(DateTimeOffset.UtcNow);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return LearningPathListItemDto.From(path);
    }
}
