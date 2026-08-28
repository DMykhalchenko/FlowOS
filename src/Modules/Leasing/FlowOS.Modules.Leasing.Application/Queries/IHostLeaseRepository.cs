// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.HostLeases;

namespace FlowOS.Modules.Leasing.Application.Queries;

public interface IHostLeaseRepository
{
    Task<HostLease?> FindAsync(TenantId tenantId, HostLeaseId id, CancellationToken cancellationToken);

    // The grantee's own view, across every venue that has offered them space — so it is keyed on the
    // actor and NOT on a tenant. A practitioner leasing from three studios is the normal case.
    Task<IReadOnlyList<HostLease>> ListForGranteeAsync(PlatformActorId granteeActorId, CancellationToken cancellationToken);

    Task<IReadOnlyList<HostLease>> ListForStudioAsync(TenantId tenantId, CancellationToken cancellationToken);

    Task AddAsync(HostLease lease, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
