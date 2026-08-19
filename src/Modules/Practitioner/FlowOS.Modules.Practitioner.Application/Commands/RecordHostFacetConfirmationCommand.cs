// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.HostFacet;

namespace FlowOS.Modules.Practitioner.Application.Commands;

// RES-010: any participant (including the host) records their confirmation.
// When ≥2 distinct confirmers have recorded, IsPresenceConfirmed becomes true.
public sealed record RecordHostFacetConfirmationCommand(
    HostFacetActivationId ActivationId,
    PlatformActorId ConfirmerActorId);

public sealed class RecordHostFacetConfirmationHandler
{
    private readonly IHostFacetRepository _repository;

    public RecordHostFacetConfirmationHandler(IHostFacetRepository repository)
        => _repository = repository;

    public async Task HandleAsync(
        RecordHostFacetConfirmationCommand command,
        CancellationToken cancellationToken)
    {
        var activation = await _repository
            .FindAsync(command.ActivationId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException("act.occurrence_not_found");

        activation.RecordConfirmation(command.ConfirmerActorId);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
