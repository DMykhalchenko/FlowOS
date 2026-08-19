// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.HostFacet;

namespace FlowOS.Modules.Practitioner.Application.Commands;

// RES-005: host facet activation is ownership-agnostic — no studio or TenantId required.
// RES-010: mutual confirmation requires ≥2 distinct people; trust is not auto-assigned.
// The returned HostFacetActivationId is the session reference participants use to confirm.
public sealed record ActivateHostFacetForEventCommand(
    PlatformActorId HostActorId,
    GeoCoordinates? Location);

public sealed class ActivateHostFacetForEventHandler
{
    private readonly IHostFacetRepository _repository;

    public ActivateHostFacetForEventHandler(IHostFacetRepository repository)
        => _repository = repository;

    public async Task<HostFacetActivationId> HandleAsync(
        ActivateHostFacetForEventCommand command,
        CancellationToken cancellationToken)
    {
        var activation = HostFacetActivation.Open(command.HostActorId, command.Location);
        await _repository.AddAsync(activation, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return activation.Id;
    }
}
