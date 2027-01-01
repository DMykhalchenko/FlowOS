// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

// #3241 — hard-remove a walk-in present part the host added by mistake (see ActOccurrence.RemoveWalkInPart).
public sealed record RemoveWalkInPartCommand(
    TenantId TenantId,
    ActOccurrenceId OccurrenceId,
    TrustSubjectRef Subject,
    TrustSubjectRef RemovedBy,
    bool ActingAsHost = false);

public sealed class RemoveWalkInPartHandler
{
    private readonly IActOccurrenceRepository _repository;

    public RemoveWalkInPartHandler(IActOccurrenceRepository repository) => _repository = repository;

    public async Task HandleAsync(RemoveWalkInPartCommand command, CancellationToken cancellationToken)
    {
        var occurrence = await _repository.FindAsync(command.OccurrenceId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("act.occurrence_not_found");

        occurrence.RemoveWalkInPart(command.Subject, command.RemovedBy, command.ActingAsHost);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
