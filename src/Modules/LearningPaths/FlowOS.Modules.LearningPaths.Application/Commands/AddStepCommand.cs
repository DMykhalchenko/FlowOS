// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Commands;

public sealed record AddStepCommand(
    TenantId TenantId, LearningPathId PathId,
    string Title, Guid? ContentPageId, Guid? ClassTypeId, bool IsRequired);

public sealed class AddStepHandler
{
    private readonly ILearningPathRepository _repository;
    public AddStepHandler(ILearningPathRepository repository) => _repository = repository;

    public async Task<LearningPathListItemDto> HandleAsync(AddStepCommand command, CancellationToken cancellationToken)
    {
        var path = await _repository.FindAsync(command.PathId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("learning_path.not_found");

        path.AddStep(command.Title, command.ContentPageId, command.ClassTypeId, command.IsRequired, DateTimeOffset.UtcNow);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return LearningPathListItemDto.From(path);
    }
}
