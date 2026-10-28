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
    IReadOnlyList<TrustSubjectRef>? ExpectedStudents = null,
    // DEC-147 (#6362) — the class's teacher at the start, who alone may conduct it; null = no teacher with a
    // platform account, and the host conducts. HostPresent is false when the teacher, not the host, is the
    // one opening the roster: that is no proof the host is in the room, so the host's part rests Pending.
    TrustSubjectRef? Conductor = null,
    bool HostPresent = true,
    // #8065 (DEC-233 item 1) — expected students who already went into the online room through FlowOS, with when.
    // OnlineJoined was consumed before this occurrence existed and declined quietly, so the open lays their
    // self-attestation instead; a subject that is not an expected student is ignored.
    IReadOnlyDictionary<TrustSubjectRef, DateTimeOffset>? OnlineJoins = null,
    // DEC-384 / #7345 — the practices of the class's parts, part 0's first; null for a class of one practice. See ActOccurrence.PracticedDisciplines.
    IReadOnlyList<string>? PracticedDisciplines = null,
    // #7347 — when the slot's alarm began, if one is going on as the occurrence opens: it is held from that moment, as if it had been open when the alarm began.
    DateTimeOffset? AlarmSinceUtc = null);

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

        var occurrence = command.HostPresent
            ? ActOccurrence.Open(command.TenantId, command.SlotId, command.HostSubject, command.ExpectedEndAt, command.Discipline, command.Conductor, command.PracticedDisciplines)
            : ActOccurrence.OpenOnSchedule(command.TenantId, command.SlotId, command.HostSubject, command.ExpectedEndAt, command.Discipline, command.Conductor, command.PracticedDisciplines);

        if (command.ExpectedTeacher is { } teacher)
            occurrence.ExpectPart(ActRole.Teacher, teacher);
        foreach (var student in command.ExpectedStudents ?? [])
            occurrence.ExpectPart(ActRole.Student, student);
        foreach (var (subject, joinedAtUtc) in command.OnlineJoins ?? new Dictionary<TrustSubjectRef, DateTimeOffset>())
            occurrence.TrySelfAttestFromOnlineJoin(subject, joinedAtUtc);

        if (command.AlarmSinceUtc is { } alarmSince)
            occurrence.HoldForAlarm(alarmSince);

        // #8658 — the loser of a concurrent open gets the same domain key the sequential second open does.
        if (!await _repository.TryAddAsync(occurrence, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException("act.occurrence_already_open");

        return new OpenActOccurrenceResult(occurrence.Id.Value);
    }
}
