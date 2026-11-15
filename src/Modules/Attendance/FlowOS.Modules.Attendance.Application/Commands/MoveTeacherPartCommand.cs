// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

// DEC-255 D21-K9 (#7428) — the host moves the Teacher part of an open class to the person who actually leads it.
public sealed record MoveTeacherPartCommand(
    TenantId TenantId,
    ActOccurrenceId OccurrenceId,
    TrustSubjectRef NewLeader,
    TrustSubjectRef MovedBy,
    bool ActingAsHost,
    DateTimeOffset Now);

public sealed class MoveTeacherPartHandler
{
    private readonly IActOccurrenceRepository _repository;

    public MoveTeacherPartHandler(IActOccurrenceRepository repository) => _repository = repository;

    public async Task HandleAsync(MoveTeacherPartCommand command, CancellationToken cancellationToken)
    {
        var occurrence = await _repository.FindAsync(command.OccurrenceId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("act.occurrence_not_found");

        occurrence.MoveTeacherPart(command.NewLeader, command.MovedBy, command.ActingAsHost, command.Now);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
