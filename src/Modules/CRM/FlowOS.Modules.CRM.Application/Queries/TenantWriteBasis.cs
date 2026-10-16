// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Application.Queries;

/// <summary>
/// The tenant write basis (<see cref="ITenantWriteBasis"/>, ADR-0025 item 3, D24-A0-1, DEC-153) read from CRM's own
/// tenant-scoped client lookup — the existing <see cref="IClientRepository.FindByLinkedActorAsync"/> serves, so no new
/// query and no widening of the cross-tenant resolver.
/// </summary>
public sealed class TenantWriteBasis : ITenantWriteBasis
{
    private readonly IClientRepository _clients;

    public TenantWriteBasis(IClientRepository clients) => _clients = clients;

    public async Task<bool> IsLinkedClientAsync(TenantId space, PlatformActorId person, CancellationToken cancellationToken)
    {
        var client = await _clients.FindByLinkedActorAsync(space, person, cancellationToken).ConfigureAwait(false);
        return client is { IsErased: false } && client.Status != ClientStatus.Blocked;
    }
}
