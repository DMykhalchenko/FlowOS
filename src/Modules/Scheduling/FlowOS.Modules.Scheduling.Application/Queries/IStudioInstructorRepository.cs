using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

public interface IStudioInstructorRepository
{
    Task<StudioInstructor?> FindAsync(StudioInstructorId id, TenantId tenantId, CancellationToken cancellationToken);
    // Cross-tenant lookup used by the student feed: find all instructor roster entries linked to the given platform actors.
    Task<IReadOnlyList<StudioInstructor>> GetByLinkedActorIdsAsync(IReadOnlyList<PlatformActorId> actorIds, CancellationToken cancellationToken);
    // Batch lookup by roster entry IDs — used by the platform discovery feed.
    Task<IReadOnlyList<StudioInstructor>> GetByIdsAsync(IReadOnlyList<StudioInstructorId> ids, CancellationToken cancellationToken);
    Task AddAsync(StudioInstructor instructor, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
