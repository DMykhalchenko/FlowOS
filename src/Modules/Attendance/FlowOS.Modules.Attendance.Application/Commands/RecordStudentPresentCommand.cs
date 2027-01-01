// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

public sealed record RecordStudentPresentCommand(
    TenantId? TenantId,
    ActOccurrenceId OccurrenceId,
    TrustSubjectRef Student,
    TrustSubjectRef RecordedBy,
    CommitKind CommitKind,
    bool ActingAsHost = false);

public sealed class RecordStudentPresentHandler
{
    private readonly IActOccurrenceRepository _repository;

    public RecordStudentPresentHandler(IActOccurrenceRepository repository) => _repository = repository;

    public async Task HandleAsync(RecordStudentPresentCommand command, CancellationToken cancellationToken)
    {
        var occurrence = await _repository.FindAsync(command.OccurrenceId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("act.occurrence_not_found");

        occurrence.RecordStudentPresent(command.Student, command.RecordedBy, command.CommitKind, command.ActingAsHost);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
