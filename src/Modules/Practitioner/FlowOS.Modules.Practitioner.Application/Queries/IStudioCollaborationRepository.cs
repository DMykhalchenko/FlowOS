using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Domain.Collaborations;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public interface IStudioCollaborationRepository
{
    Task<StudioCollaboration?> FindAsync(CollaborationId id, CancellationToken cancellationToken);
    Task<IReadOnlyList<StudioCollaboration>> GetByTenantAsync(TenantId tenantId, int skip, int take, CancellationToken cancellationToken);
    Task<IReadOnlyList<StudioCollaboration>> GetByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task AddAsync(StudioCollaboration collaboration, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
