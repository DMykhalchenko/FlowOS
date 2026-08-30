// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Integrations;

namespace FlowOS.Modules.Practitioner.Application.Queries;

// TRC-PRACTITIONER-CALENDAR-001/TRC-GOOGLE-CALENDAR-001 (#4399) — the read side of the Settings
// connect/status/disconnect UI. Deliberately does not expose Credential: OAuthCredential is never
// read outside the domain/application layer that owns decrypting it (integration-ownership-blueprint.md
// "never exposed in domain events" extends here — a Web-layer DTO is exactly that kind of exposure).
public sealed record GetPractitionerIntegrationStatusQuery(PlatformActorId ActorId, PractitionerIntegrationProvider Provider);

public sealed record PractitionerIntegrationStatusDto(
    PractitionerIntegrationStatus Status, DateTimeOffset? UpdatedAtUtc, IntegrationFailureReason? DegradeReason);

public sealed class GetPractitionerIntegrationStatusHandler
{
    private readonly IPractitionerIntegrationRepository _repository;

    public GetPractitionerIntegrationStatusHandler(IPractitionerIntegrationRepository repository) => _repository = repository;

    public async Task<PractitionerIntegrationStatusDto> HandleAsync(GetPractitionerIntegrationStatusQuery query, CancellationToken cancellationToken)
    {
        var integration = await _repository.FindAsync(query.ActorId, query.Provider, cancellationToken).ConfigureAwait(false);
        return integration is null
            ? new PractitionerIntegrationStatusDto(PractitionerIntegrationStatus.Disconnected, null, null)
            : new PractitionerIntegrationStatusDto(integration.Status, integration.UpdatedAtUtc, integration.DegradeReason);
    }
}
