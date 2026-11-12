// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Application.GoogleCalendar;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Integrations;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Integrations;

namespace FlowOS.Web.Practitioner;

// G3 (#10257) — which Google calendar FlowOS writes a practitioner's classes to. A connection made with
// the non-sensitive scopes (calendar.app.created + calendar.freebusy) writes only to a secondary calendar
// «FlowOS» that FlowOS creates on the person's account; a connection made earlier with calendar.events
// keeps writing to the primary one. Lives in Web because it composes the Practitioner integration with the
// Integrations adapter, which the two modules may not do between themselves.
public sealed class PractitionerFlowOsCalendar
{
    public const string PrimaryCalendarId = "primary";
    public const string CalendarSummary = "FlowOS";

    private readonly IGoogleCalendarAdapter _adapter;
    private readonly PractitionerGoogleCalendarCall _calls;
    private readonly SetPractitionerFlowOsCalendarHandler _remember;
    private readonly IPractitionerIntegrationRepository _integrations;
    private readonly PractitionerGoogleAccessTokens _tokens;
    private readonly TimeProvider _time;

    public PractitionerFlowOsCalendar(
        IGoogleCalendarAdapter adapter,
        PractitionerGoogleCalendarCall calls,
        SetPractitionerFlowOsCalendarHandler remember,
        IPractitionerIntegrationRepository integrations,
        PractitionerGoogleAccessTokens tokens,
        TimeProvider time)
    {
        _adapter = adapter;
        _calls = calls;
        _remember = remember;
        _integrations = integrations;
        _tokens = tokens;
        _time = time;
    }

    // The calendar to write to for this connection, creating the secondary one the first time. Error is set,
    // and CalendarId null, when it could not be created — the caller records the push as failed, not lost.
    public async Task<PractitionerCalendarTarget> ResolveAsync(
        PractitionerIntegrationId integrationId, bool usesAppCalendar, string? flowOsCalendarId, string accessToken, CancellationToken cancellationToken)
    {
        if (!usesAppCalendar)
            return new PractitionerCalendarTarget(PrimaryCalendarId, null);

        if (flowOsCalendarId is not null)
            return new PractitionerCalendarTarget(flowOsCalendarId, null);

        var call = await _calls
            .ExecuteAsync(integrationId, accessToken, (token, ct) => _adapter.CreateCalendarAsync(token, CalendarSummary, ct), _time.GetUtcNow(), cancellationToken)
            .ConfigureAwait(false);

        if (call.Outcome is not PractitionerGoogleCallOutcome.Succeeded || call.Value is not { } created)
            return new PractitionerCalendarTarget(null, call.Failure?.Message ?? "google.calendar_create_failed");

        await _remember.HandleAsync(new SetPractitionerFlowOsCalendarCommand(integrationId, created), cancellationToken).ConfigureAwait(false);
        return new PractitionerCalendarTarget(created, null);
    }

    // Right after the connect callback, so the calendar is there before the first class and two quick
    // pushes cannot each create one. Best effort: a failure here is repaired by the first push.
    public async Task EnsureForActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var integration = await _integrations.FindAsync(actorId, PractitionerIntegrationProvider.GoogleCalendar, cancellationToken).ConfigureAwait(false);
        if (integration is not { UsesAppCalendar: true, FlowOsCalendarId: null, Credential: not null })
            return;

        var token = await _tokens.ResolveAsync(integration, _time.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (token.Outcome != GoogleAccessTokenOutcome.Available)
            return;

        await ResolveAsync(integration.Id, true, null, token.AccessToken!, cancellationToken).ConfigureAwait(false);
    }
}

public sealed record PractitionerCalendarTarget(string? CalendarId, string? Error);
