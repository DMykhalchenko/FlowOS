using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

public interface IStudioInstructorRepository
{
    Task<StudioInstructor?> FindAsync(StudioInstructorId id, TenantId tenantId, CancellationToken cancellationToken);
    Task AddAsync(StudioInstructor instructor, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
