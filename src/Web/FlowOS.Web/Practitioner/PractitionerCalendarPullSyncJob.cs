// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Application.GoogleCalendar;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Integrations;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using FlowOS.Modules.Scheduling.Application.Commands;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Practitioner;

// #4746 — outcome of an on-demand retry, distinct from the periodic RunAsync's plain synced-count: the
// Settings button needs to tell the practitioner apart from "fixed" vs "still broken, reconnect", not just
// log a number nobody reads.
public enum PractitionerCalendarRetryOutcome
{
    Synced,
    StillDegraded,
    NotFound,
}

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
    private readonly PractitionerGoogleAccessTokens _tokens;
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
        PractitionerGoogleAccessTokens tokens,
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
        _tokens = tokens;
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

            if (await AttemptSyncAsync(integration, target.ActorId, target.AccessToken, now, windowStart, windowEnd, cancellationToken).ConfigureAwait(false))
                synced++;
        }

        return synced;
    }

    // #4746 — the Settings "Retry" action: Degraded has no other path back (nothing calls RetrySync()
    // today, and the periodic tick above only ever looks at Connected via GetAllConnectedAsync), so this
    // is on-demand, not a flag the next tick happens to notice. RetrySync() alone would only flip the
    // status to Syncing and leave it there — AttemptSyncAsync below is what actually resolves it back to
    // Connected or Degraded, in the same call, the same way a periodic attempt does.
    public async Task<PractitionerCalendarRetryOutcome> RetryAsync(PlatformActorId actorId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var integration = await _integrations
            .FindAsync(actorId, PractitionerIntegrationProvider.GoogleCalendar, cancellationToken)
            .ConfigureAwait(false);
        if (integration is null)
            return PractitionerCalendarRetryOutcome.NotFound;

        // Throws practitioner_integration.not_degraded if the row isn't Degraded — a Retry click reaching
        // here from any other state is a stale UI, not a case to swallow silently.
        integration.RetrySync();

        var token = await _tokens.ResolveAsync(integration, now, cancellationToken).ConfigureAwait(false);
        switch (token.Outcome)
        {
            case GoogleAccessTokenOutcome.Available:
                break;

            case GoogleAccessTokenOutcome.RefreshFailed:
                integration.MarkDegraded(IntegrationFailureReason.RefreshFailed);
                await _integrations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return PractitionerCalendarRetryOutcome.StillDegraded;

            // Unreadable: a data fault on our side (corrupt/undecryptable blob), not the practitioner's —
            // same "skip, do not blame them" convention as Prepare's own read. RetrySync()'s in-memory
            // Syncing transition is never saved here, so the row is untouched in the database.
            default:
                return PractitionerCalendarRetryOutcome.StillDegraded;
        }

        var windowStart = now;
        var windowEnd = now + WindowForward;
        var synced = await AttemptSyncAsync(integration, actorId, token.AccessToken!, now, windowStart, windowEnd, cancellationToken).ConfigureAwait(false);
        return synced ? PractitionerCalendarRetryOutcome.Synced : PractitionerCalendarRetryOutcome.StillDegraded;
    }

    // Assumes `integration` is already Syncing (via StartSync or RetrySync). Resolves it to Connected
    // (busy blocks persisted, availability/conflicts refreshed) or Degraded (failure recorded, event
    // published) and returns whether it synced — shared by the periodic tick and the on-demand retry so
    // the two attempt paths cannot drift apart.
    private async Task<bool> AttemptSyncAsync(
        PractitionerIntegration integration, PlatformActorId actorId, string accessToken,
        DateTimeOffset now, DateTimeOffset windowStart, DateTimeOffset windowEnd, CancellationToken cancellationToken)
    {
        // #4570 — a 401 here gets exactly ONE silent refresh and one retry before anything is
        // recorded, per google-calendar-blueprint.md's error table. #4562 covers the token whose
        // stored expiry says it is dead; this covers the token whose stored expiry says it is fine
        // and Google disagrees — the only authority on which is Google's own answer.
        PractitionerGoogleCallResult<IReadOnlyList<GoogleCalendarBusyBlock>> call;
        try
        {
            call = await _calls
                .ExecuteAsync(
                    integration.Id, accessToken,
                    (token, ct) => integration.UsesAppCalendar
                        ? _adapter.QueryFreeBusyAsync(token, CalendarId, windowStart, windowEnd, ct)
                        : _adapter.ListBusyBlocksAsync(token, CalendarId, windowStart, windowEnd, ct),
                    now, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The Syncing transition above is in memory only UNTIL something saves — and since #4570 a 401
            // refresh does save, committing Syncing. So an exception the wrapper does not model (a network
            // fault, a malformed response) would leave the row Syncing FOREVER: GetAllConnectedAsync
            // skips it, StartSync/RetrySync both refuse it, and MarkDegraded is never reached again —
            // Settings shows neither Connected nor Degraded. Any failure of this call is this integration's
            // failure, recorded as one, and the caller's run continues with the next target.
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
            _logger.LogWarning(failure, "Pull-sync ListBusyBlocksAsync failed for integration {IntegrationId}.", integration.Id.Value);
            integration.MarkDegraded(
                call.Outcome is PractitionerGoogleCallOutcome.RefreshFailed
                    ? IntegrationFailureReason.RefreshFailed
                    : IntegrationFailureReason.ProviderError);
            await _integrations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await _events
                .PublishAsync(new PractitionerCalendarSyncFailed(actorId, integration.Id, failure.Message, now), cancellationToken)
                .ConfigureAwait(false);
            return false;
        }

        var busyBlocks = call.Value!;

        integration.MarkSyncCompleted();
        await _integrations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await _complete
            .HandleAsync(
                new CompletePractitionerCalendarPullSyncCommand(
                    integration.Id, actorId, windowStart, windowEnd,
                    busyBlocks.Select(b => new PractitionerCalendarBusyRange(b.Start, b.End)).ToList()),
                cancellationToken)
            .ConfigureAwait(false);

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
                    new UpdateAvailabilityBlocksCommand(actorId, windowStart, windowEnd, clippedBlocks),
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "Pull-sync UpdateAvailabilityBlocksCommand failed for integration {IntegrationId}.", integration.Id.Value);
        }

        // Conflicts are read back AFTER Complete has persisted this window's fresh busy-block set, so
        // this run's own detections (not a stale prior run's) are what gets counted.
        var conflicts = await _conflicts
            .HandleAsync(new GetPractitionerCalendarConflictsQuery(actorId, windowStart, windowEnd), cancellationToken)
            .ConfigureAwait(false);

        await _events
            .PublishAsync(
                new PractitionerCalendarSyncCompleted(
                    actorId, integration.Id, SessionsPushed: 0, BusyBlocksDetected: busyBlocks.Count, ConflictsDetected: conflicts.Count, now),
                cancellationToken)
            .ConfigureAwait(false);

        return true;
    }
}
