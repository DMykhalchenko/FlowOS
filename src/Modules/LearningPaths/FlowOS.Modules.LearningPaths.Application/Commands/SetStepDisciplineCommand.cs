// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Commands;

/// <summary>D20-L3 (#7392): the discipline a plan step is closed by (null — by hand).</summary>
public sealed record SetStepDisciplineCommand(PlanOwner Owner, LearningPathId PathId, StepId StepId, string? DisciplineKey);

public sealed class SetStepDisciplineHandler
{
    private readonly ILearningPathRepository _repository;
    private readonly TimeProvider _clock;

    public SetStepDisciplineHandler(ILearningPathRepository repository, TimeProvider clock)
    {
        _repository = repository;
        _clock = clock;
    }

    public async Task<LearningPathDetailDto> HandleAsync(SetStepDisciplineCommand command, CancellationToken cancellationToken)
    {
        var path = await _repository.FindAsync(command.PathId, command.Owner, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("learning_path.not_found");

        path.SetStepDiscipline(command.StepId, command.DisciplineKey, _clock.GetUtcNow());
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return LearningPathDetailDto.From(path);
    }
}
