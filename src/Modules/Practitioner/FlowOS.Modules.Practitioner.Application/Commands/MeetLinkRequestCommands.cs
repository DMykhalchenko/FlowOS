// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Integrations;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Practitioner.Application.Commands;

// DEC-406 (#10259), docs/architecture/google-meet-links.md §3 — the instructor's wish for a Google Meet link on a class. The Web worker
// composes this with the Integrations adapter (Practitioner may not reference it) and Scheduling's SetSlotMeetingLinkCommand; this file is
// the Practitioner half: make the wish, find what the worker needs to act on it, record how the attempt went.

// Idempotent: a wish already made for the class (a double submit, a redelivery) is returned, not duplicated.
public sealed record RequestMeetLinkCommand(TenantId? TenantId, Guid SessionId, PlatformActorId PractitionerActorId);

public sealed class RequestMeetLinkHandler
{
    private readonly IMeetLinkRequestRepository _requests;
    private readonly TimeProvider _time;

    public RequestMeetLinkHandler(IMeetLinkRequestRepository requests, TimeProvider time)
    {
        _requests = requests;
        _time = time;
    }

    public async Task<MeetLinkRequest> HandleAsync(RequestMeetLinkCommand command, CancellationToken cancellationToken)
    {
        var existing = await _requests.FindBySessionAsync(command.TenantId, command.SessionId, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
            return existing;

        var request = MeetLinkRequest.Create(command.TenantId, command.SessionId, command.PractitionerActorId, _time.GetUtcNow());
        await _requests.AddAsync(request, cancellationToken).ConfigureAwait(false);
        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return request;
    }
}

// «Спробувати ще раз» — only a Failed wish starts again; a missing one is the same answer as a class that is not yours.
public sealed record RetryMeetLinkCommand(TenantId? TenantId, Guid SessionId);

public sealed class RetryMeetLinkHandler
{
    private readonly IMeetLinkRequestRepository _requests;
    private readonly TimeProvider _time;

    public RetryMeetLinkHandler(IMeetLinkRequestRepository requests, TimeProvider time)
    {
        _requests = requests;
        _time = time;
    }

    public async Task HandleAsync(RetryMeetLinkCommand command, CancellationToken cancellationToken)
    {
        var request = await _requests.FindBySessionAsync(command.TenantId, command.SessionId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("meet_link_request.not_found");

        request.Retry(_time.GetUtcNow());
        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

// What the worker needs to act on one pending wish. NotConnected cannot be cured by waiting. NoEvent is the usual case for a draft: the class's
// calendar event is made by the outbox push only when the class is PUBLISHED (a draft raises no ScheduleCreated), and publishing an online class
// needs its link (INV-SCH-008) — so the Meet cannot wait for that event; the worker makes the event itself (owner, 2026-11-14) and records it as
// synced, which the later publish push then skips. Ready means the event already exists and only needs its Meet link.
public enum MeetLinkPreparationOutcome
{
    NotConnected = 0,
    NoEvent = 1,
    NoToken = 2,
    Ready = 3,
}

public sealed record MeetLinkPreparation(
    MeetLinkPreparationOutcome Outcome,
    PractitionerIntegrationId? IntegrationId = null,
    string? AccessToken = null,
    string? GoogleEventId = null,
    string? GoogleCalendarId = null,
    bool UsesAppCalendar = false,
    string? FlowOsCalendarId = null);

// The port the Web job depends on, so the job's decisions can be tested without the token machinery behind the handler.
public interface IMeetLinkPreparer
{
    Task<MeetLinkPreparation> HandleAsync(MeetLinkRequest request, CancellationToken cancellationToken);
}

public sealed class PrepareMeetLinkHandler : IMeetLinkPreparer
{
    // The id Google accepts for a connection that still writes to the primary calendar (a record made before the secondary «FlowOS» one).
    private const string PrimaryCalendar = "primary";

    private readonly IPractitionerIntegrationRepository _integrations;
    private readonly IPractitionerCalendarSyncRecordRepository _records;
    private readonly PractitionerGoogleAccessTokens _tokens;
    private readonly TimeProvider _time;
    private readonly ILogger<PrepareMeetLinkHandler> _logger;

    public PrepareMeetLinkHandler(
        IPractitionerIntegrationRepository integrations,
        IPractitionerCalendarSyncRecordRepository records,
        PractitionerGoogleAccessTokens tokens,
        TimeProvider time,
        ILogger<PrepareMeetLinkHandler> logger)
    {
        _integrations = integrations;
        _records = records;
        _tokens = tokens;
        _time = time;
        _logger = logger;
    }

    public async Task<MeetLinkPreparation> HandleAsync(MeetLinkRequest request, CancellationToken cancellationToken)
    {
        var integration = await _integrations
            .FindAsync(request.PractitionerActorId, PractitionerIntegrationProvider.GoogleCalendar, cancellationToken)
            .ConfigureAwait(false);

        if (integration is not { Status: PractitionerIntegrationStatus.Connected or PractitionerIntegrationStatus.Degraded } || integration.Credential is null)
            return new MeetLinkPreparation(MeetLinkPreparationOutcome.NotConnected);

        var record = await _records.FindAsync(integration.Id, request.TenantId, request.SessionId, cancellationToken).ConfigureAwait(false);

        var token = await _tokens.ResolveAsync(integration, _time.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (token.Outcome != GoogleAccessTokenOutcome.Available)
        {
            _logger.LogWarning("No usable Google access token for actor {ActorId} ({Outcome}) — the Meet link waits.", request.PractitionerActorId.Value, token.Outcome);
            return new MeetLinkPreparation(MeetLinkPreparationOutcome.NoToken);
        }

        if (record is not { State: CalendarSyncState.Synced, GoogleEventId: { } eventId })
        {
            return new MeetLinkPreparation(
                MeetLinkPreparationOutcome.NoEvent, integration.Id, token.AccessToken,
                UsesAppCalendar: integration.UsesAppCalendar, FlowOsCalendarId: integration.FlowOsCalendarId);
        }

        return new MeetLinkPreparation(
            MeetLinkPreparationOutcome.Ready, integration.Id, token.AccessToken, eventId, record.GoogleCalendarId ?? PrimaryCalendar);
    }
}

// How one attempt ended, decided by the Web worker from what Google and Scheduling answered.
public enum MeetLinkAttemptOutcome
{
    LinkSet = 0,
    TryAgain = 1,
    Refused = 2,
}

public sealed record RecordMeetLinkAttemptCommand(Guid RequestId, TenantId? TenantId, Guid SessionId, MeetLinkAttemptOutcome Outcome, string? Reason = null);

public sealed class RecordMeetLinkAttemptHandler
{
    private readonly IMeetLinkRequestRepository _requests;
    private readonly TimeProvider _time;

    public RecordMeetLinkAttemptHandler(IMeetLinkRequestRepository requests, TimeProvider time)
    {
        _requests = requests;
        _time = time;
    }

    public async Task HandleAsync(RecordMeetLinkAttemptCommand command, CancellationToken cancellationToken)
    {
        var request = await _requests.FindBySessionAsync(command.TenantId, command.SessionId, cancellationToken).ConfigureAwait(false);

        // Gone, or already finished by a concurrent sweep or a retry: nothing to record.
        if (request is not { State: MeetLinkRequestState.Pending } || request.Id != command.RequestId)
            return;

        var now = _time.GetUtcNow();
        switch (command.Outcome)
        {
            case MeetLinkAttemptOutcome.LinkSet:
                // Fulfilled: the link is on the class, so the wish has nothing left to say — and it holds the actor's id, so it does not linger.
                request.MarkReady(now);
                await _requests.RemoveAsync(request, cancellationToken).ConfigureAwait(false);
                break;
            case MeetLinkAttemptOutcome.Refused:
                request.Fail(command.Reason ?? "refused", now);
                break;
            default:
                request.RecordAttempt(command.Reason ?? "not_ready", now);
                break;
        }

        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
