// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Gamification.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Gamification;

/// <summary>
/// #10291 (DEC-404 item 1, owner 2026-11-13) — the attended-visit ledger started empty at #7398, so every streak and counter began at
/// launch. This replays every class sealed before the live consumer existed into the ledger, mapped by the live path's own
/// <see cref="AttendedVisitsReconciler.ResolveAsync"/>, and records visits only: <b>no reward and no achievement</b> for a threshold the
/// history crosses. A rule created after launch counts from its own creation (DEC-403 item 3), so a replayed visit never fires one.
/// </summary>
/// <remarks>
/// Idempotent and safe on every boot, the shape of DisciplineMasteryBackfill: a class that already has a visit is skipped in one read,
/// and <see cref="RecordAttendedVisitHistoryHandler"/> adds only a subject the class has none for. A class with no mappable student (a
/// studio actor with no client, a teacher's walk-in) stays unrecorded and is looked at again on the next boot — cheap, and bounded by
/// <see cref="LiveSince"/>. In the Web layer because it composes Attendance, Scheduling, CRM and Gamification, as the live path does.
/// </remarks>
internal static class AttendedVisitsHistoryBackfill
{
    /// <summary>
    /// When the live consumer reached main (#7398 merged as #10283). A class sealed after it went through the live path; this is a margin,
    /// not a boundary of correctness — a class on either side of it is skipped if it already has a visit.
    /// </summary>
    internal static readonly DateTimeOffset LiveSince = new(2026, 11, 13, 8, 15, 16, TimeSpan.Zero);

    internal static async Task<int> RunAsync(
        IActOccurrenceRepository occurrences,
        IAttendedVisitRepository visits,
        AttendedVisitsReconciler classes,
        RecordAttendedVisitHistoryHandler record,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        var sealedIds = await occurrences.ListSealedIdsAsync(LiveSince, cancellationToken).ConfigureAwait(false);
        var recorded = await visits.GetRecordedOccurrenceIdsAsync(cancellationToken).ConfigureAwait(false);

        var added = 0;
        foreach (var occurrenceId in sealedIds.Where(id => !recorded.Contains(id.Value)))
        {
            if (await classes.ResolveAsync(occurrenceId, cancellationToken).ConfigureAwait(false) is not { Present.Count: > 0 } attended)
                continue;

            added += await record.HandleAsync(
                new RecordAttendedVisitHistoryCommand(attended.Owner, attended.OccurrenceId, attended.AttendedAt, attended.Present),
                cancellationToken).ConfigureAwait(false);
        }

        if (added > 0)
            logger.LogInformation("Attended-visit history: {Added} visit(s) replayed from classes sealed before the live consumer.", added);
        return added;
    }
}
