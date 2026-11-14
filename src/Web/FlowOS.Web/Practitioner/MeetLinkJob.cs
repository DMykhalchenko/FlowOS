// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Modules.Integrations.Application.GoogleCalendar;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Practitioner;

// DEC-406 (#10259), docs/architecture/google-meet-links.md §3 — fulfils the instructor's wish for a Google Meet link on a class.
// Lives in Web because it composes three modules none of which may reference another: Practitioner (the wish, the connection, the
// class's calendar event), Integrations (the adapter port), Scheduling (the class's own meeting link, set through its own command —
// Scheduling learns nothing about Google, it receives a link as it does when a teacher pastes one).
//
// The Meet is requested on the class's calendar event. A DRAFT has none (the outbox push makes it only when the class is published, and an online
// class cannot be published without its link — INV-SCH-008), so with no event the worker MAKES it, with the Meet request, and records it as
// synced; the push at publish then finds it already synced and skips, so there is never a second one. With an event (a class already published) the
// worker reads its link, or asks for one with a patch.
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
    private readonly GetSlotForEditHandler _slots;
    private readonly CompletePractitionerCalendarSyncHandler _completeSync;
    private readonly PractitionerFlowOsCalendar _calendar;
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
        GetSlotForEditHandler slots,
        CompletePractitionerCalendarSyncHandler completeSync,
        PractitionerFlowOsCalendar calendar,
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
        _slots = slots;
        _completeSync = completeSync;
        _calendar = calendar;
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
            case MeetLinkPreparationOutcome.NoToken:
                return (MeetLinkAttemptOutcome.TryAgain, "no_token");
        }

        var integrationId = prepared.IntegrationId!.Value;
        var link = prepared.Outcome == MeetLinkPreparationOutcome.NoEvent
            ? await CreateEventWithMeetAsync(request, prepared, cancellationToken).ConfigureAwait(false)
            : await ReadOrAddMeetAsync(integrationId, prepared, cancellationToken).ConfigureAwait(false);

        if (link.Failure is { } failure)
            return failure;

        return await SetLinkOnClassAsync(request, link.Url, cancellationToken).ConfigureAwait(false);
    }

    // No event yet (a draft): make it, with the Meet request, in the calendar the push would use, and record it as synced so the publish push skips.
    private async Task<(string? Url, (MeetLinkAttemptOutcome, string?)? Failure)> CreateEventWithMeetAsync(
        MeetLinkRequest request, MeetLinkPreparation prepared, CancellationToken cancellationToken)
    {
        var integrationId = prepared.IntegrationId!.Value;
        var slot = await _slots
            .HandleAsync(new GetSlotForEditQuery(request.TenantId, new ScheduleSlotId(request.SessionId), request.PractitionerActorId), cancellationToken)
            .ConfigureAwait(false);
        if (slot is null)
            return (null, (MeetLinkAttemptOutcome.Refused, "slot_not_found"));

        var target = await _calendar
            .ResolveAsync(integrationId, prepared.UsesAppCalendar, prepared.FlowOsCalendarId, prepared.AccessToken!, cancellationToken)
            .ConfigureAwait(false);
        if (target.CalendarId is not { } calendarId)
            return (null, (MeetLinkAttemptOutcome.TryAgain, "calendar_unavailable"));

        // The same anti-corruption payload the class's own push uses: title, start, end, «Online» — no booking, student or payment data.
        var payload = new GoogleCalendarEventPayload(slot.Title, slot.StartUtc, slot.EndUtc, location: "Online", publicDescription: null);
        var call = await _calls
            .ExecuteAsync(
                integrationId, prepared.AccessToken!,
                (token, ct) => _adapter.InsertEventWithMeetAsync(token, calendarId, payload, ct),
                _time.GetUtcNow(), cancellationToken)
            .ConfigureAwait(false);

        if (call.Outcome is not PractitionerGoogleCallOutcome.Succeeded || call.Value is not { } inserted)
            return (null, FailureOf(call.Outcome, call.Failure));

        await _completeSync
            .HandleAsync(
                new CompletePractitionerCalendarSyncCommand(
                    request.TenantId, integrationId, request.SessionId, inserted.EventId, null, prepared.UsesAppCalendar ? calendarId : null),
                cancellationToken)
            .ConfigureAwait(false);

        // Google creates the conference synchronously when measured; if it has not finished, the event now exists and the next tick only reads it.
        return inserted.MeetUrl is { } url ? (url, null) : (null, (MeetLinkAttemptOutcome.TryAgain, "google_pending"));
    }

    // An event exists (a published class): its link if it already has one, else ask for one with a patch.
    private async Task<(string? Url, (MeetLinkAttemptOutcome, string?)? Failure)> ReadOrAddMeetAsync(
        PractitionerIntegrationId integrationId, MeetLinkPreparation prepared, CancellationToken cancellationToken)
    {
        var calendarId = prepared.GoogleCalendarId!;
        var eventId = prepared.GoogleEventId!;
        var call = await _calls
            .ExecuteAsync(
                integrationId, prepared.AccessToken!,
                async (token, ct) => await _adapter.GetMeetUrlAsync(token, calendarId, eventId, ct).ConfigureAwait(false)
                    ?? await _adapter.AddMeetToEventAsync(token, calendarId, eventId, ct).ConfigureAwait(false),
                _time.GetUtcNow(), cancellationToken)
            .ConfigureAwait(false);

        if (call.Outcome is not PractitionerGoogleCallOutcome.Succeeded)
            return (null, FailureOf(call.Outcome, call.Failure));

        return call.Value is { } url ? (url, null) : (null, (MeetLinkAttemptOutcome.TryAgain, "google_pending"));
    }

    // A refusal Google will repeat (the scope, an event it will not give a conference) is final; an expired credential or a transient fault is
    // tried again until the wish runs out of attempts.
    private static (MeetLinkAttemptOutcome, string?) FailureOf(PractitionerGoogleCallOutcome outcome, Exception? failure)
    {
        var status = (failure as GoogleCalendarApiException)?.StatusCode;
        return status is 400 or 403 or 404
            ? (MeetLinkAttemptOutcome.Refused, $"google_{status}")
            : (MeetLinkAttemptOutcome.TryAgain, outcome.ToString());
    }

    private async Task<(MeetLinkAttemptOutcome Outcome, string? Reason)> SetLinkOnClassAsync(MeetLinkRequest request, string? link, CancellationToken cancellationToken)
    {
        if (link is null)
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
