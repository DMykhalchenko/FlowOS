// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Modules.Integrations.Application.GoogleCalendar;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Practitioner;

// DEC-406 (#10259), docs/architecture/google-meet-links.md §3 — fulfils the instructor's wish for a Google Meet link on a class.
// Lives in Web because it composes three modules none of which may reference another: Practitioner (the wish, the connection, the
// class's calendar event), Integrations (the adapter port), Scheduling (the class's own meeting link, set through its own command —
// Scheduling learns nothing about Google, it receives a link as it does when a teacher pastes one).
//
// The Meet is requested on the class's EXISTING calendar event (a patch), never by inserting a second one: the class's own calendar push
// makes the event from the outbox, so a wish made right after the class is saved waits (NoEventYet) until that record is Synced.
// The link is never logged or returned: it is a DEC-163 secret of the class and reaches only SetSlotMeetingLinkCommand.
public sealed class MeetLinkJob
{
    private const int BatchSize = 20;

    private readonly IReleaseFlagGate _flags;
    private readonly IMeetLinkRequestRepository _requests;
    private readonly IMeetLinkPreparer _prepare;
    private readonly RecordMeetLinkAttemptHandler _record;
    private readonly IGoogleCalendarAdapter _adapter;
    private readonly PractitionerGoogleCalendarCall _calls;
    private readonly SetSlotMeetingLinkHandler _setLink;
    private readonly TimeProvider _time;
    private readonly ILogger<MeetLinkJob> _logger;

    public MeetLinkJob(
        IReleaseFlagGate flags,
        IMeetLinkRequestRepository requests,
        IMeetLinkPreparer prepare,
        RecordMeetLinkAttemptHandler record,
        IGoogleCalendarAdapter adapter,
        PractitionerGoogleCalendarCall calls,
        SetSlotMeetingLinkHandler setLink,
        TimeProvider time,
        ILogger<MeetLinkJob> logger)
    {
        _flags = flags;
        _requests = requests;
        _prepare = prepare;
        _record = record;
        _adapter = adapter;
        _calls = calls;
        _setLink = setLink;
        _time = time;
        _logger = logger;
    }

    // Returns how many wishes this run settled one way or the other (a wish that merely waits does not count).
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        if (!_flags.IsEnabled(ReleaseFlags.IntegrationsGoogleMeetLink))
            return 0;

        var pending = await _requests.GetPendingAsync(BatchSize, cancellationToken).ConfigureAwait(false);
        var settled = 0;
        foreach (var request in pending)
        {
            var outcome = await ProcessAsync(request, cancellationToken).ConfigureAwait(false);
            await _record
                .HandleAsync(new RecordMeetLinkAttemptCommand(request.Id, request.TenantId, request.SessionId, outcome.Outcome, outcome.Reason), cancellationToken)
                .ConfigureAwait(false);
            if (outcome.Outcome != MeetLinkAttemptOutcome.TryAgain)
                settled++;
        }

        return settled;
    }

    private async Task<(MeetLinkAttemptOutcome Outcome, string? Reason)> ProcessAsync(MeetLinkRequest request, CancellationToken cancellationToken)
    {
        var prepared = await _prepare.HandleAsync(request, cancellationToken).ConfigureAwait(false);
        switch (prepared.Outcome)
        {
            case MeetLinkPreparationOutcome.NotConnected:
                return (MeetLinkAttemptOutcome.Refused, "not_connected");
            case MeetLinkPreparationOutcome.NoEventYet:
                return (MeetLinkAttemptOutcome.TryAgain, "no_event_yet");
            case MeetLinkPreparationOutcome.NoToken:
                return (MeetLinkAttemptOutcome.TryAgain, "no_token");
        }

        var calendarId = prepared.GoogleCalendarId!;
        var eventId = prepared.GoogleEventId!;
        var call = await _calls
            .ExecuteAsync(
                prepared.IntegrationId!.Value, prepared.AccessToken!,
                (token, ct) => _adapter.AddMeetToEventAsync(token, calendarId, eventId, ct),
                _time.GetUtcNow(), cancellationToken)
            .ConfigureAwait(false);

        if (call.Outcome is not PractitionerGoogleCallOutcome.Succeeded)
        {
            // A refusal Google will repeat (the scope, an event it will not give a conference) is final; an expired credential or a
            // transient fault is tried again until the wish runs out of attempts.
            var status = (call.Failure as GoogleCalendarApiException)?.StatusCode;
            return status is 400 or 403 or 404
                ? (MeetLinkAttemptOutcome.Refused, $"google_{status}")
                : (MeetLinkAttemptOutcome.TryAgain, call.Outcome.ToString());
        }

        // null while Google has not finished creating the conference (asynchronous in general, synchronous when measured).
        if (call.Value is not { } link)
            return (MeetLinkAttemptOutcome.TryAgain, "google_pending");

        try
        {
            await _setLink
                .HandleAsync(new SetSlotMeetingLinkCommand(request.TenantId, new ScheduleSlotId(request.SessionId), link, request.PractitionerActorId), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (InvalidOperationException ex)
        {
            // The class is gone, over, or not this person's: nothing a retry can change. The reason is the domain's own key, never the link.
            _logger.LogWarning("Meet link for session {SessionId} could not be set on the class: {Reason}.", request.SessionId, ex.Message);
            return (MeetLinkAttemptOutcome.Refused, "slot_" + ex.Message);
        }

        return (MeetLinkAttemptOutcome.LinkSet, null);
    }
}
