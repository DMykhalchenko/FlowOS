// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

// #3142 — the clock-driven open. Mirrors OpenActOccurrenceCommand's shape (the composition root resolves
// ExpectedEndAt / discipline / expected parts from Scheduling; Attendance never reads Scheduling's clock,
// DEC-059) but differs in two ways that matter:
//   1. It lays the Host part PENDING (ActOccurrence.OpenOnSchedule), because no host touched this class.
//   2. It is IDEMPOTENT — a slot already opened (by a host via OpenActOccurrenceCommand, or by a prior
//      sweep) is a NO-OP, not an error. A background sweep runs repeatedly over the same slots, so the
//      manual path's `throw act.occurrence_already_open` guard would turn normal operation into a crash
//      loop. It returns the existing occurrence's id with AlreadyOpen=true so the caller can tell the two
//      apart without catching an exception.
public sealed record OpenOccurrenceOnScheduleCommand(
    // Null for a class with no studio (DEC-364): an independent teacher's class, host = the teacher.
    TenantId? TenantId,
    SlotId SlotId,
    TrustSubjectRef HostSubject,
    DateTimeOffset ExpectedEndAt,
    string? Discipline = null,
    TrustSubjectRef? ExpectedTeacher = null,
    IReadOnlyList<TrustSubjectRef>? ExpectedStudents = null,
    // DEC-147 (#6362) — see OpenActOccurrenceCommand.Conductor.
    TrustSubjectRef? Conductor = null,
    // DEC-384 / #7345 — the practices of the class's parts, part 0's first; null for a class of one practice. See ActOccurrence.PracticedDisciplines.
    IReadOnlyList<string>? PracticedDisciplines = null,
    // #7347 — see OpenActOccurrenceCommand.AlarmSinceUtc.
    DateTimeOffset? AlarmSinceUtc = null);

public sealed record OpenOccurrenceOnScheduleResult(Guid OccurrenceId, bool AlreadyOpen);

public sealed class OpenOccurrenceOnScheduleHandler
{
    private readonly IActOccurrenceRepository _repository;

    public OpenOccurrenceOnScheduleHandler(IActOccurrenceRepository repository) => _repository = repository;

    public async Task<OpenOccurrenceOnScheduleResult> HandleAsync(
        OpenOccurrenceOnScheduleCommand command, CancellationToken cancellationToken)
    {
        var existing = await _repository.FindBySlotAsync(command.SlotId, command.TenantId, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
            return new OpenOccurrenceOnScheduleResult(existing.Id.Value, AlreadyOpen: true);

        var occurrence = ActOccurrence.OpenOnSchedule(
            command.TenantId, command.SlotId, command.HostSubject, command.ExpectedEndAt, command.Discipline, command.Conductor,
            command.PracticedDisciplines);

        if (command.ExpectedTeacher is { } teacher)
            occurrence.ExpectPart(ActRole.Teacher, teacher);
        foreach (var student in command.ExpectedStudents ?? [])
            occurrence.ExpectPart(ActRole.Student, student);

        if (command.AlarmSinceUtc is { } alarmSince)
            occurrence.HoldForAlarm(alarmSince);

        if (await _repository.TryAddAsync(occurrence, cancellationToken).ConfigureAwait(false))
            return new OpenOccurrenceOnScheduleResult(occurrence.Id.Value, AlreadyOpen: false);

        // #8658 — another opener committed the same (tenant, slot) between our read and our insert: the same
        // no-op as finding it up front, answered with the winner's id.
        var winner = await _repository.FindBySlotAsync(command.SlotId, command.TenantId, cancellationToken).ConfigureAwait(false);
        return new OpenOccurrenceOnScheduleResult(
            winner?.Id.Value ?? throw new InvalidOperationException("act.occurrence_already_open"), AlreadyOpen: true);
    }
}
