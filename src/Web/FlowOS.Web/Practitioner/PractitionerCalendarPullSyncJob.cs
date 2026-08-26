// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Application.GoogleCalendar;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Integrations;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Practitioner;

// TRC-PRACTITIONER-CALENDAR-002/TRC-GOOGLE-CALENDAR-001/TRC-INTEGRATIONS-OWNERSHIP-001 (#4435) — the
// clock-driven pull sync, factored OUT of the timer (PractitionerCalendarPullSyncWorker) so it is
// directly testable, mirroring ClassLifecycleSweeper (#3142). Lives in Web because it composes
// Practitioner (integrations + busy blocks) and Integrations (IGoogleCalendarAdapter) — neither module
// may reference the other (AGENTS.md).
//
// Window: [now, now + 30 days), matching google-calendar-blueprint.md's Pattern B pull-sync window
// (events.list timeMin=now, timeMax=now+30d).
public sealed class PractitionerCalendarPullSyncJob
{
    private const string CalendarId = "primary";
    public static readonly TimeSpan WindowForward = TimeSpan.FromDays(30);

    private readonly PreparePractitionerCalendarPullSyncHandler _prepare;
    private readonly CompletePractitionerCalendarPullSyncHandler _complete;
    private readonly IGoogleCalendarAdapter _adapter;
    private readonly GetPractitionerCalendarConflictsHandler _conflicts;
    private readonly IPractitionerCalendarSyncEventPublisher _events;
    private readonly ILogger<PractitionerCalendarPullSyncJob> _logger;

    public PractitionerCalendarPullSyncJob(
        PreparePractitionerCalendarPullSyncHandler prepare,
        CompletePractitionerCalendarPullSyncHandler complete,
        IGoogleCalendarAdapter adapter,
        GetPractitionerCalendarConflictsHandler conflicts,
        IPractitionerCalendarSyncEventPublisher events,
        ILogger<PractitionerCalendarPullSyncJob> logger)
    {
        _prepare = prepare;
        _complete = complete;
        _adapter = adapter;
        _conflicts = conflicts;
        _events = events;
        _logger = logger;
    }

    // Returns the count of integrations successfully synced this run.
    public async Task<int> RunAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var targets = await _prepare.HandleAsync(new PreparePractitionerCalendarPullSyncCommand(), cancellationToken).ConfigureAwait(false);
        if (targets.Count == 0)
            return 0;

        var windowStart = now;
        var windowEnd = now + WindowForward;
        var synced = 0;

        foreach (var target in targets)
        {
            IReadOnlyList<GoogleCalendarBusyBlock> busyBlocks;
            try
            {
                busyBlocks = await _adapter
                    .ListBusyBlocksAsync(target.AccessToken, CalendarId, windowStart, windowEnd, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (InvalidOperationException ex)
            {
                // One integration's failure must not abort the whole run — the next tick retries it.
                _logger.LogWarning(ex, "Pull-sync ListBusyBlocksAsync failed for integration {IntegrationId}.", target.IntegrationId.Value);
                await _events
                    .PublishAsync(new PractitionerCalendarSyncFailed(target.ActorId, target.IntegrationId, ex.Message, now), cancellationToken)
                    .ConfigureAwait(false);
                continue;
            }

            await _complete
                .HandleAsync(
                    new CompletePractitionerCalendarPullSyncCommand(
                        target.IntegrationId, target.ActorId, windowStart, windowEnd,
                        busyBlocks.Select(b => new PractitionerCalendarBusyRange(b.Start, b.End)).ToList()),
                    cancellationToken)
                .ConfigureAwait(false);
            synced++;

            // Conflicts are read back AFTER Complete has persisted this window's fresh busy-block set, so
            // this run's own detections (not a stale prior run's) are what gets counted.
            var conflicts = await _conflicts
                .HandleAsync(new GetPractitionerCalendarConflictsQuery(target.ActorId, windowStart, windowEnd), cancellationToken)
                .ConfigureAwait(false);

            await _events
                .PublishAsync(
                    new PractitionerCalendarSyncCompleted(
                        target.ActorId, target.IntegrationId, SessionsPushed: 0, BusyBlocksDetected: busyBlocks.Count, ConflictsDetected: conflicts.Count, now),
                    cancellationToken)
                .ConfigureAwait(false);
        }

        return synced;
    }
}
