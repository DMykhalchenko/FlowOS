// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

public interface IStudioInstructorRepository
{
    Task<StudioInstructor?> FindAsync(StudioInstructorId id, TenantId tenantId, CancellationToken cancellationToken);
    // The tenant's roster, ordered by display name — populates the create/edit class form's required
    // instructor select (#3261). Archived rows (DEC-258) are not on it. Tenant-scoped: an instructor belongs to exactly one studio.
    Task<IReadOnlyList<StudioInstructor>> GetByTenantAsync(TenantId tenantId, CancellationToken cancellationToken);
    // Cross-tenant lookup used by the student feed: find all instructor roster entries linked to the given platform actors.
    Task<IReadOnlyList<StudioInstructor>> GetByLinkedActorIdsAsync(IReadOnlyList<PlatformActorId> actorIds, CancellationToken cancellationToken);
    // Batch lookup by roster entry IDs — used by the platform discovery feed.
    Task<IReadOnlyList<StudioInstructor>> GetByIdsAsync(IReadOnlyList<StudioInstructorId> ids, CancellationToken cancellationToken);
    Task AddAsync(StudioInstructor instructor, CancellationToken cancellationToken);
    // #4750 — the scoped-delete path's removal. Caller (DeleteStudioInstructorHandler) has already
    // verified the row is unlinked and unreferenced before calling this.
    Task RemoveAsync(StudioInstructor instructor, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
