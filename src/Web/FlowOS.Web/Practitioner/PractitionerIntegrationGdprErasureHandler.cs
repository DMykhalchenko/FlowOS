// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Practitioner;

// TRC-PRACTITIONER-CALENDAR-001/TRC-GOOGLE-CALENDAR-001/TRC-INTEGRATIONS-OWNERSHIP-001 (#4417) — the
// GDPR-erasure-triggered half of the revoke flow. The event to consume: PrivacyRequestCompleted
// (src/Modules/Platform/FlowOS.Modules.Platform.Domain/Privacy/PrivacyRequestEvents.cs), filtered to
// RequestType == AccountDeletion — the platform's existing "an erasure obligation was discharged" signal
// (#3860/#3883), not a new event invented for this task. Erasure itself is carried out by a human,
// out of band (#3878); this handler reacts to the operator marking that request Completed by revoking
// every PractitionerIntegration record the erased actor holds, across every provider — mirrors
// PrivacyRequestCompletedNotificationHandler's own payload-reading discipline.
public sealed class PractitionerIntegrationGdprErasureHandler : IOutboxEventHandler
{
    private readonly IPractitionerIntegrationRepository _repository;
    private readonly RevokePractitionerIntegrationHandler _revoke;
    private readonly ILogger<PractitionerIntegrationGdprErasureHandler> _logger;

    public PractitionerIntegrationGdprErasureHandler(
        IPractitionerIntegrationRepository repository,
        RevokePractitionerIntegrationHandler revoke,
        ILogger<PractitionerIntegrationGdprErasureHandler> logger)
    {
        _repository = repository;
        _revoke = revoke;
        _logger = logger;
    }

    public string EventType => typeof(FlowOS.Modules.Platform.Domain.Privacy.PrivacyRequestCompleted).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<PrivacyRequestCompletedPayload>(message.Payload);

        // Same discipline as PrivacyRequestResolvedNotificationHandler: every member checked, not just
        // the null literal, because a MISSING field deserializes to a default that reads as a different,
        // wrong answer — a null RequestType here would default to ordinal 0 (DataExport) and this handler
        // would silently do nothing for a real deletion, which is the one outcome GDPR erasure cannot
        // tolerate being silent about.
        if (payload?.ActorId is null || payload.RequestType is null)
            throw new InvalidOperationException("outbox.privacy_request_completed_unreadable");

        if (payload.RequestType.Value != PrivacyRequestType.AccountDeletion)
            return;

        var actorId = new PlatformActorId(payload.ActorId.Value);
        var integrations = await _repository.GetByActorAsync(actorId, cancellationToken).ConfigureAwait(false);

        foreach (var integration in integrations)
        {
            // RevokePractitionerIntegrationHandler re-reads the row via FindAsync and is idempotent
            // (PractitionerIntegration.Revoke no-ops from Disconnected) — a redelivered outbox message
            // sweeps the same actor again safely, per IOutboxEventHandler's own at-least-once contract.
            try
            {
                await _revoke
                    .HandleAsync(new RevokePractitionerIntegrationCommand(actorId, integration.Provider), cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (InvalidOperationException ex)
            {
                // A single provider's revoke failing must not abandon the sweep for the actor's other
                // providers — logged so the gap is visible, not thrown so the whole outbox row is not
                // stuck redelivering forever over one already-broken record.
                _logger.LogWarning(
                    ex,
                    "GDPR-erasure revoke failed for actor {ActorId}/{Provider} — continuing with the actor's remaining integrations.",
                    actorId.Value, integration.Provider);
            }
        }
    }

    private sealed record GuidValue(Guid Value);

    private sealed record PrivacyRequestCompletedPayload(GuidValue? ActorId, PrivacyRequestType? RequestType);
}
