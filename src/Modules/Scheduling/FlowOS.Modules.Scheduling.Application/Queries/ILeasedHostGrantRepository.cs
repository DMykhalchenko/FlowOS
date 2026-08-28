// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;

namespace FlowOS.Modules.Scheduling.Application.Queries;

public interface ILeasedHostGrantRepository
{
    // Every grant this actor holds AT this venue. Both keys are required: a grant is a fact about one
    // studio's space, and an actor leasing hall A from studio X must not be read as authorised in studio Y.
    Task<IReadOnlyList<LeasedHostGrant>> ListForActorAsync(
        TenantId tenantId, PlatformActorId granteeActorId, CancellationToken cancellationToken);

    Task<LeasedHostGrant?> FindAsync(Guid hostLeaseId, CancellationToken cancellationToken);

    void Add(LeasedHostGrant grant);

    // #4652 — there is deliberately no Remove. An ended grant is TOMBSTONED, never deleted: deleting it
    // left nothing for a late, retried activation to collide with, and it came back permanently.

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
