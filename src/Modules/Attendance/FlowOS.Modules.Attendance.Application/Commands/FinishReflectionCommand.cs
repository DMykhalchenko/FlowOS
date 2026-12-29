// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

public sealed record FinishReflectionCommand(TenantId TenantId, ActOccurrenceId OccurrenceId, TrustSubjectRef Self);

public sealed class FinishReflectionHandler
{
    private readonly IActOccurrenceRepository _repository;

    private readonly TimeProvider _clock;

    public FinishReflectionHandler(IActOccurrenceRepository repository, TimeProvider clock)
    {
        _repository = repository;
        _clock = clock;
    }

    public async Task HandleAsync(FinishReflectionCommand command, CancellationToken cancellationToken)
    {
        var occurrence = await _repository.FindAsync(command.OccurrenceId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("act.occurrence_not_found");

        occurrence.FinishReflection(command.Self, _clock.GetUtcNow());
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
