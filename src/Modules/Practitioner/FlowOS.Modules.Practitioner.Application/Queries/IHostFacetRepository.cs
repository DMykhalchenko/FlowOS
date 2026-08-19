// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Domain.HostFacet;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public interface IHostFacetRepository
{
    Task<HostFacetActivation?> FindAsync(HostFacetActivationId id, CancellationToken cancellationToken);
    Task AddAsync(HostFacetActivation activation, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
