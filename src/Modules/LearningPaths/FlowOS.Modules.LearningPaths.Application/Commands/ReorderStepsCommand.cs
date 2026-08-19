// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Commands;

public sealed record ReorderStepsCommand(
    TenantId TenantId, LearningPathId PathId, IReadOnlyList<Guid> OrderedStepIds);

public sealed class ReorderStepsHandler
{
    private readonly ILearningPathRepository _repository;
    public ReorderStepsHandler(ILearningPathRepository repository) => _repository = repository;

    public async Task<LearningPathListItemDto> HandleAsync(ReorderStepsCommand command, CancellationToken cancellationToken)
    {
        var path = await _repository.FindAsync(command.PathId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("learning_path.not_found");

        path.ReorderSteps(command.OrderedStepIds, DateTimeOffset.UtcNow);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return LearningPathListItemDto.From(path);
    }
}
