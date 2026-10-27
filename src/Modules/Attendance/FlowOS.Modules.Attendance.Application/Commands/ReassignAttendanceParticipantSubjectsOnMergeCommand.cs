// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

public sealed record ReassignAttendanceParticipantSubjectsOnMergeCommand(Guid SurvivorAccountId, Guid RetiredAccountId);

// #6092, DEC-137 §4/§6 — this module's step of the orchestrated, re-runnable account merge: every
// ParticipantPart the retired account holds on a still-open occurrence moves onto the survivor.
// AttendanceRecord (the legacy per-booking Present/NoShow model) is untouched — it is keyed by CRM
// ClientId, not by actor, so it never carries the person reference this step re-points (see
// AttendanceRecord.Create's own signature). Sealed occurrences are deliberately out of scope — see
// ParticipantSubjectReassignedOnMerge's doc-comment.
//
// Idempotent by construction, same shape as the sibling Telegram-binding step (#6113): reads the
// retired account's still-open occurrences fresh on every call, so a redelivery of the same
// PlatformAccountsMerged (at-least-once, ADR-0015) finds nothing left to reassign and no-ops — including
// the case where an occurrence sealed between deliveries, which simply falls out of the query's own
// status filter rather than being treated as an error.
public sealed class ReassignAttendanceParticipantSubjectsOnMergeHandler
{
    private readonly IActOccurrenceRepository _repository;

    public ReassignAttendanceParticipantSubjectsOnMergeHandler(IActOccurrenceRepository repository) =>
        _repository = repository;

    public async Task HandleAsync(ReassignAttendanceParticipantSubjectsOnMergeCommand command, CancellationToken cancellationToken)
    {
        var retiredActorId = PlatformActorId.From(command.RetiredAccountId);
        var retiredSubject = TrustSubjectRef.From(retiredActorId);

        var occurrences = await _repository
            .FindOpenOrClosingByParticipantSubjectAsync(retiredSubject, cancellationToken)
            .ConfigureAwait(false);
        if (occurrences.Count == 0)
            return; // Not every merged pair has a still-open occurrence to re-point — a no-op, not a refusal.

        var survivorActorId = PlatformActorId.From(command.SurvivorAccountId);
        var survivorSubject = TrustSubjectRef.From(survivorActorId);

        foreach (var occurrence in occurrences)
        {
            // Both identities independently checked into the SAME still-open roster — a per-row
            // conflict, skipped rather than blocking every other occurrence in this step (DEC-137 §6).
            if (occurrence.Parts.Any(p => p.Subject == retiredSubject) && occurrence.Parts.Any(p => p.Subject == survivorSubject))
                continue;

            occurrence.ReassignParticipantSubject(retiredSubject, survivorSubject);
        }

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
