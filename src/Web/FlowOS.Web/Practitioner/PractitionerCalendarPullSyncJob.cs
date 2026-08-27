// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Application.GoogleCalendar;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Integrations;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using FlowOS.Modules.Scheduling.Application.Commands;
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
    private readonly PractitionerGoogleCalendarCall _calls;
    private readonly GetPractitionerCalendarConflictsHandler _conflicts;
    private readonly UpdateAvailabilityBlocksHandler _availability;
    private readonly IPractitionerIntegrationRepository _integrations;
    private readonly IPractitionerCalendarSyncEventPublisher _events;
    private readonly ILogger<PractitionerCalendarPullSyncJob> _logger;

    public PractitionerCalendarPullSyncJob(
        PreparePractitionerCalendarPullSyncHandler prepare,
        CompletePractitionerCalendarPullSyncHandler complete,
        IGoogleCalendarAdapter adapter,
        PractitionerGoogleCalendarCall calls,
        GetPractitionerCalendarConflictsHandler conflicts,
        UpdateAvailabilityBlocksHandler availability,
        IPractitionerIntegrationRepository integrations,
        IPractitionerCalendarSyncEventPublisher events,
        ILogger<PractitionerCalendarPullSyncJob> logger)
    {
        _prepare = prepare;
        _complete = complete;
        _adapter = adapter;
        _calls = calls;
        _conflicts = conflicts;
        _availability = availability;
        _integrations = integrations;
        _events = events;
        _logger = logger;
    }

    // Returns the count of integrations successfully synced this run.
    public async Task<int> RunAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var targets = await _prepare.HandleAsync(new PreparePractitionerCalendarPullSyncCommand(now), cancellationToken).ConfigureAwait(false);
        if (targets.Count == 0)
            return 0;

        var windowStart = now;
        var windowEnd = now + WindowForward;
        var synced = 0;

        foreach (var target in targets)
        {
            // Drive the aggregate's own Connected -> Syncing -> {Connected, Degraded} lifecycle
            // (PractitionerIntegration.StartSync/MarkSyncCompleted/MarkDegraded) around every attempt.
            // Before this, nothing in the pull path ever called these — a persistent provider failure
            // (e.g. a 401 the practitioner's token can no longer clear) was logged at Warning and
            // otherwise silently swallowed: the aggregate stayed Connected forever, Settings kept
            // showing "connected", and the practitioner was never told to reconnect (#4525).
            var integration = await _integrations.FindByIdAsync(target.IntegrationId, cancellationToken).ConfigureAwait(false);
            if (integration is null)
                continue; // revoked/deleted between Prepare's read and here — nothing left to update.

            integration.StartSync();

            // #4570 — a 401 here gets exactly ONE silent refresh and one retry before anything is
            // recorded, per google-calendar-blueprint.md's error table. #4562 covers the token whose
            // stored expiry says it is dead; this covers the token whose stored expiry says it is fine
            // and Google disagrees — the only authority on which is Google's own answer.
            PractitionerGoogleCallResult<IReadOnlyList<GoogleCalendarBusyBlock>> call;
            try
            {
                call = await _calls
                    .ExecuteAsync(
                        target.IntegrationId, target.AccessToken,
                        (token, ct) => _adapter.ListBusyBlocksAsync(token, CalendarId, windowStart, windowEnd, ct),
                        now, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // StartSync above is in memory only UNTIL something saves — and since #4570 a 401 refresh
                // does save, committing Syncing. So an exception the wrapper does not model (a network
                // fault, a malformed response) would leave the row Syncing FOREVER: GetAllConnectedAsync
                // skips it, StartSync refuses it, and MarkDegraded is never reached again — Settings shows
                // neither Connected nor Degraded. Any failure of this call is this integration's failure,
                // recorded as one, and the run continues with the next practitioner.
                call = new PractitionerGoogleCallResult<IReadOnlyList<GoogleCalendarBusyBlock>>(
                    PractitionerGoogleCallOutcome.ProviderError, null, new InvalidOperationException(ex.Message, ex));
            }

            if (call.Outcome is not PractitionerGoogleCallOutcome.Succeeded)
            {
                // One integration's failure must not abort the whole run — the next tick retries it, but
                // only while still Connected: MarkDegraded moves this one out of
                // GetAllConnectedAsync's set, so a token that keeps failing stops being retried every 15
                // minutes and instead waits for the practitioner to reconnect (Settings shows Degraded).
                var failure = call.Failure!;
                _logger.LogWarning(failure, "Pull-sync ListBusyBlocksAsync failed for integration {IntegrationId}.", target.IntegrationId.Value);
                // The reason is NOT persisted today — MarkDegraded uses it only to refuse TokenExpired, and
                // nothing in Settings tells "reconnect required" from "Google is down". It is still named
                // correctly at the one place that knows which happened, so recording it on the aggregate
                // later is a domain change and not an archaeology exercise across three call sites.
                integration.MarkDegraded(
                    call.Outcome is PractitionerGoogleCallOutcome.RefreshFailed
                        ? IntegrationFailureReason.RefreshFailed
                        : IntegrationFailureReason.ProviderError);
                await _integrations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                await _events
                    .PublishAsync(new PractitionerCalendarSyncFailed(target.ActorId, target.IntegrationId, failure.Message, now), cancellationToken)
                    .ConfigureAwait(false);
                continue;
            }

            var busyBlocks = call.Value!;

            integration.MarkSyncCompleted();
            await _integrations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            await _complete
                .HandleAsync(
                    new CompletePractitionerCalendarPullSyncCommand(
                        target.IntegrationId, target.ActorId, windowStart, windowEnd,
                        busyBlocks.Select(b => new PractitionerCalendarBusyRange(b.Start, b.End)).ToList()),
                    cancellationToken)
                .ConfigureAwait(false);
            synced++;

            // Populates PractitionerAvailability (#4479) from this run's busy blocks so #4480's
            // PractitionerAvailabilityGuard has data to enforce against (#4486). Its own try/catch mirrors
            // ListBusyBlocksAsync's above: a failure here must not lose this run's already-persisted busy
            // blocks or block the next target, since Complete has already committed.
            //
            // Clipped to [windowStart, windowEnd): ReplaceRangesInWindow rejects any range extending past
            // the window (scheduling.availability_range_outside_window), but Google returns an in-progress
            // event's real, unclipped start — an event that began before `now` (windowStart) has
            // Start < windowStart on every tick. Without clipping, that one block fails validation and
            // ReplaceRangesInWindow rejects the WHOLE batch before applying any of it, so a practitioner
            // with an ongoing calendar event at sync time would silently get no availability update at all.
            var clippedBlocks = busyBlocks
                .Select(b => new AvailabilityBlockInput(
                    b.Start < windowStart ? windowStart : b.Start,
                    b.End > windowEnd ? windowEnd : b.End))
                .Where(b => b.EndUtc > b.StartUtc)
                .ToList();

            try
            {
                await _availability
                    .HandleAsync(
                        new UpdateAvailabilityBlocksCommand(target.ActorId, windowStart, windowEnd, clippedBlocks),
                        cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (InvalidOperationException ex)
            {
                _logger.LogWarning(ex, "Pull-sync UpdateAvailabilityBlocksCommand failed for integration {IntegrationId}.", target.IntegrationId.Value);
            }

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
