// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Commands;

public sealed record ChangeLearningPathFormCommand(PlanOwner Owner, LearningPathId PathId, PathFormSpec Form);

public sealed class ChangeLearningPathFormHandler
{
    private readonly ILearningPathRepository _repository;
    private readonly TimeProvider _clock;
    public ChangeLearningPathFormHandler(ILearningPathRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public Task<LearningPathDetailDto> HandleAsync(ChangeLearningPathFormCommand command, CancellationToken cancellationToken)
        => LearningPathConflict.RunAsync(async () =>
        {
            var path = await _repository.FindAsync(command.PathId, command.Owner, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("learning_path.not_found");

            path.ChangeForm(command.Form, _clock.GetUtcNow());
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return LearningPathDetailDto.From(path);
        });
}
