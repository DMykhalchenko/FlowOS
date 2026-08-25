// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Integrations;

namespace FlowOS.Modules.Practitioner.Application.Commands;

public sealed record InitiatePractitionerOAuthCommand(PlatformActorId ActorId, PractitionerIntegrationProvider Provider);

// TRC-PRACTITIONER-CALENDAR-001/TRC-GOOGLE-CALENDAR-001 (#4416) — the cross-studio single-record
// invariant (integration-ownership-blueprint.md "Cross-studio aggregation"), proven at THIS layer: a
// find-or-create by (ActorId, Provider), backed by PractitionerIntegrationConfiguration's DB-level
// unique index as the actual invariant enforcer. This handler queries first rather than blindly
// inserting and catching the constraint violation — a caught unique-violation is a worse failure mode
// than a read, and every call site here already pays for the read regardless (Create still needs to
// know whether to skip it).
public sealed class InitiatePractitionerOAuthHandler
{
    private readonly IPractitionerIntegrationRepository _repository;

    public InitiatePractitionerOAuthHandler(IPractitionerIntegrationRepository repository) => _repository = repository;

    public async Task HandleAsync(InitiatePractitionerOAuthCommand command, CancellationToken cancellationToken)
    {
        var integration = await _repository.FindAsync(command.ActorId, command.Provider, cancellationToken).ConfigureAwait(false);

        if (integration is null)
        {
            integration = PractitionerIntegration.Create(command.ActorId, command.Provider);
            await _repository.AddAsync(integration, cancellationToken).ConfigureAwait(false);
        }

        // Idempotent from Connecting too (PractitionerIntegration.InitiateOAuth's own remark) — a
        // practitioner who abandons the consent dialog and starts again from either studio context must
        // not be refused for landing back here.
        integration.InitiateOAuth();

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
