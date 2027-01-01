// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

public sealed record RecordTeacherPresentCommand(
    TenantId? TenantId,
    ActOccurrenceId OccurrenceId,
    TrustSubjectRef Teacher,
    TrustSubjectRef RecordedBy,
    bool ActingAsHost = false);

public sealed class RecordTeacherPresentHandler
{
    private readonly IActOccurrenceRepository _repository;

    public RecordTeacherPresentHandler(IActOccurrenceRepository repository) => _repository = repository;

    public async Task HandleAsync(RecordTeacherPresentCommand command, CancellationToken cancellationToken)
    {
        var occurrence = await _repository.FindAsync(command.OccurrenceId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("act.occurrence_not_found");

        occurrence.RecordTeacherPresent(command.Teacher, command.RecordedBy, command.ActingAsHost);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
