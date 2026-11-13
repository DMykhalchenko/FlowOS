// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Commands;

/// <summary>
/// #10291 (DEC-404 item 1) — one class sealed before the attendance consumer existed, as the history replay found it: the same owner,
/// time and present subjects the live reconcile would have sent.
/// </summary>
public sealed record RecordAttendedVisitHistoryCommand(
    RewardOwner Owner,
    Guid OccurrenceId,
    DateTimeOffset AttendedAt,
    IReadOnlyCollection<GamificationSubject> Present);

/// <summary>
/// Records the visits of a past class and <b>nothing else</b> (DEC-404 item 1): no points, no rule badge, no achievement — a threshold
/// crossed in the past is not rewarded, and an achievement the history already reaches unlocks at the person's next live visit, when the
/// live reconcile counts the replayed visits with it. Only a subject the class has no visit for is added: a visit the live path already
/// recorded, voided or moved is left exactly as it is, so a re-run, or a replay racing a live reconcile, adds nothing twice.
/// </summary>
public sealed class RecordAttendedVisitHistoryHandler
{
    private readonly IAttendedVisitRepository _visits;
    private readonly TimeProvider _clock;

    public RecordAttendedVisitHistoryHandler(IAttendedVisitRepository visits, TimeProvider clock)
    {
        _visits = visits;
        _clock = clock;
    }

    public Task<int> HandleAsync(RecordAttendedVisitHistoryCommand command, CancellationToken cancellationToken)
        => GamificationConflict.RunAsync(async () =>
        {
            var recorded = (await _visits.GetByOccurrenceAsync(command.OccurrenceId, cancellationToken).ConfigureAwait(false))
                .Select(v => v.Subject)
                .ToHashSet();

            var now = _clock.GetUtcNow();
            var added = 0;
            foreach (var subject in command.Present.Distinct())
            {
                if (recorded.Contains(subject))
                    continue;

                await _visits.AddAsync(AttendedVisit.Record(command.Owner, subject, command.OccurrenceId, command.AttendedAt, now), cancellationToken).ConfigureAwait(false);
                added++;
            }

            if (added > 0)
                await _visits.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return added;
        });
}
