// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Commands;

public sealed record UnpublishLearningPathCommand(PlanOwner Owner, LearningPathId PathId);

public sealed class UnpublishLearningPathHandler
{
    private readonly ILearningPathRepository _repository;
    public UnpublishLearningPathHandler(ILearningPathRepository repository) => _repository = repository;

    public async Task<LearningPathDetailDto> HandleAsync(UnpublishLearningPathCommand command, CancellationToken cancellationToken)
    {
        var path = await _repository.FindAsync(command.PathId, command.Owner, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("learning_path.not_found");

        path.Unpublish(DateTimeOffset.UtcNow);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return LearningPathDetailDto.From(path);
    }
}
