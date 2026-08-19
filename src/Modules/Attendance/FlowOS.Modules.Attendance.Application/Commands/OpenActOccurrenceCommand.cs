// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

// #2278 — ExpectedTeacher/ExpectedStudents pre-populate the roster (Pending parts) from the
// pre-signed contract at Open time: a named hired teacher distinct from the host, and every
// confirmed booking whose client is platform-linked. Unlinked clients (walk-in-equivalent) are
// simply not represented as a Pending part yet — DEC-057's surrogate subject is a separate,
// undelivered decision; the roster surface still lists them, just without a check-in action.
//
// #3087 — ExpectedEndAt is required and sits before the optional parameters on purpose. The composition
// root resolves it from the slot; Attendance must never read Scheduling's clock itself (DEC-059).
public sealed record OpenActOccurrenceCommand(
    TenantId TenantId,
    SlotId SlotId,
    TrustSubjectRef HostSubject,
    DateTimeOffset ExpectedEndAt,
    string? Discipline = null,
    TrustSubjectRef? ExpectedTeacher = null,
    IReadOnlyList<TrustSubjectRef>? ExpectedStudents = null);

public sealed record OpenActOccurrenceResult(Guid OccurrenceId);

public sealed class OpenActOccurrenceHandler
{
    private readonly IActOccurrenceRepository _repository;

    public OpenActOccurrenceHandler(IActOccurrenceRepository repository) => _repository = repository;

    public async Task<OpenActOccurrenceResult> HandleAsync(OpenActOccurrenceCommand command, CancellationToken cancellationToken)
    {
        var existing = await _repository.FindBySlotAsync(command.SlotId, command.TenantId, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
            throw new InvalidOperationException("act.occurrence_already_open");

        var occurrence = ActOccurrence.Open(command.TenantId, command.SlotId, command.HostSubject, command.ExpectedEndAt, command.Discipline);

        if (command.ExpectedTeacher is { } teacher)
            occurrence.ExpectPart(ActRole.Teacher, teacher);
        foreach (var student in command.ExpectedStudents ?? [])
            occurrence.ExpectPart(ActRole.Student, student);

        await _repository.AddAsync(occurrence, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new OpenActOccurrenceResult(occurrence.Id.Value);
    }
}
