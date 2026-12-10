// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Commands;

/// <summary>D52-J4 (board LearningPlanStepSeries): the recurring series whose attended class closes a plan step (null — by its discipline or by hand).</summary>
public sealed record SetStepSeriesCommand(PlanOwner Owner, LearningPathId PathId, StepId StepId, Guid? SeriesId);

public sealed class SetStepSeriesHandler
{
    private readonly ILearningPathRepository _repository;
    private readonly TimeProvider _clock;

    public SetStepSeriesHandler(ILearningPathRepository repository, TimeProvider clock)
    {
        _repository = repository;
        _clock = clock;
    }

    public async Task<LearningPathDetailDto> HandleAsync(SetStepSeriesCommand command, CancellationToken cancellationToken)
    {
        var path = await _repository.FindAsync(command.PathId, command.Owner, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("learning_path.not_found");

        path.SetStepSeries(command.StepId, command.SeriesId, _clock.GetUtcNow());
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return LearningPathDetailDto.From(path);
    }
}
