// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Attendance.Infrastructure.PlatformAdmin;

/// <summary>
/// #5879 second slice. Covers every <c>TrustSubjectRef</c>-carrying row under <c>ActOccurrence</c>:
/// <c>occurrence_parts.subject</c>, <c>occurrence_issued_signals.signaller</c>/<c>subject</c>, <c>occurrence_finished_reflections.subject</c>, and
/// <c>occurrence_composed_ledger_edges.from_subject</c>/<c>to_subject</c> — the spec's Attendance
/// "subject"/"from_subject"/"to_subject" columns. <c>attendance_records.client_id</c> is deliberately NOT
/// probed here: it is a module-local client id, not an actor id (spec → "client-scoped modules go through
/// CRM"), and needs the CRM <c>linked_actor_id</c> resolution hop this slice does not implement yet —
/// excluded with that reason in <c>EmptinessProbeRegistryCoverageTests</c>.
/// </summary>
public sealed class AttendanceOccurrenceEmptinessProbe : IEmptinessProbe
{
    private readonly AttendanceDbContext _db;

    public AttendanceOccurrenceEmptinessProbe(AttendanceDbContext db) => _db = db;

    public string SourceName => "Attendance.ActOccurrence";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var subject = TrustSubjectRef.From(actorId);
        var any = await _db.ActOccurrences
            .AnyAsync(
                o => o.Parts.Any(p => p.Subject == subject)
                  || o.IssuedSignals.Any(s => s.Signaller == subject || s.Subject == subject)
                  || o.FinishedReflections.Any(f => f.Subject == subject)
                  || o.ComposedLedgerEdges.Any(e => e.From == subject || e.To == subject),
                cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
