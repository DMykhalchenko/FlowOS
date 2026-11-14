// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Integrations;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Practitioner.Application.Commands;

// DEC-406 (#10259), docs/architecture/google-meet-links.md — the Practitioner half of making a Google Meet link for a class BEFORE the class exists: whose Google connection to use and
// the access token for it. The Web client composes this with the Integrations adapter (Practitioner may not reference it): make the event with its Meet request, take the link, create the
// class with it, then record the event as synced so the class's own calendar push skips it.
//
// Why the event is made first: an online class cannot exist without its link — not in a draft either (INV-SCH-008 and the database check ck_schedule_slots_online_link, found on the
// staging walk of 2026-11-14) — and a link needs an event. So the event comes first, and the class is created already carrying the link.
public enum MeetEventPreparationOutcome
{
    NotConnected = 0,
    NoToken = 1,
    Ready = 2,
}

public sealed record MeetEventPreparation(
    MeetEventPreparationOutcome Outcome,
    PractitionerIntegrationId? IntegrationId = null,
    string? AccessToken = null,
    bool UsesAppCalendar = false,
    string? FlowOsCalendarId = null);

public sealed class PrepareMeetEventHandler
{
    private readonly IPractitionerIntegrationRepository _integrations;
    private readonly PractitionerGoogleAccessTokens _tokens;
    private readonly TimeProvider _time;
    private readonly ILogger<PrepareMeetEventHandler> _logger;

    public PrepareMeetEventHandler(
        IPractitionerIntegrationRepository integrations,
        PractitionerGoogleAccessTokens tokens,
        TimeProvider time,
        ILogger<PrepareMeetEventHandler> logger)
    {
        _integrations = integrations;
        _tokens = tokens;
        _time = time;
        _logger = logger;
    }

    public async Task<MeetEventPreparation> HandleAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        var integration = await _integrations.FindAsync(actor, PractitionerIntegrationProvider.GoogleCalendar, cancellationToken).ConfigureAwait(false);
        if (integration is not { Status: PractitionerIntegrationStatus.Connected or PractitionerIntegrationStatus.Degraded } || integration.Credential is null)
            return new MeetEventPreparation(MeetEventPreparationOutcome.NotConnected);

        var token = await _tokens.ResolveAsync(integration, _time.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (token.Outcome != GoogleAccessTokenOutcome.Available)
        {
            _logger.LogWarning("No usable Google access token for actor {ActorId} ({Outcome}) — no Meet link can be made.", actor.Value, token.Outcome);
            return new MeetEventPreparation(MeetEventPreparationOutcome.NoToken);
        }

        return new MeetEventPreparation(MeetEventPreparationOutcome.Ready, integration.Id, token.AccessToken, integration.UsesAppCalendar, integration.FlowOsCalendarId);
    }
}
