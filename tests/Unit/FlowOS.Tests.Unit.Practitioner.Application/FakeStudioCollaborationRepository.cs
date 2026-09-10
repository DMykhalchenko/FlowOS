using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Tests.Unit.Practitioner.Application;

internal sealed class FakeStudioCollaborationRepository : IStudioCollaborationRepository
{
    private readonly Dictionary<CollaborationId, StudioCollaboration> _store = [];
    public bool SaveChangesCalled { get; private set; }

    public Task<StudioCollaboration?> FindAsync(CollaborationId id, CancellationToken cancellationToken)
    {
        _store.TryGetValue(id, out var c);
        return Task.FromResult(c);
    }

    public Task<IReadOnlyList<StudioCollaboration>> GetByTenantAsync(TenantId tenantId, int skip, int take, CancellationToken cancellationToken)
    {
        IReadOnlyList<StudioCollaboration> results = _store.Values
            .Where(c => c.TenantId == tenantId).Skip(skip).Take(take).ToList();
        return Task.FromResult(results);
    }

    public Task<IReadOnlyList<StudioCollaboration>> GetByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        IReadOnlyList<StudioCollaboration> results = _store.Values
            .Where(c => c.PractitionerActorId == actorId).ToList();
        return Task.FromResult(results);
    }

    public Task<IReadOnlyList<StudioCollaboration>> GetPendingRequestsByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<StudioCollaboration>>([]);

    public Task<IReadOnlyList<StudioCollaboration>> GetLiveByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        IReadOnlyList<StudioCollaboration> results = _store.Values
            .Where(c => c.TenantId == tenantId
                && c.Status is CollaborationStatus.Active or CollaborationStatus.Paused)
            .ToList();
        return Task.FromResult(results);
    }

    public Task<IReadOnlyList<PractitionerProfileId>> GetActiveProfileIdsByTenantsAsync(
        IReadOnlyList<TenantId> tenantIds, CancellationToken cancellationToken)
    {
        IReadOnlyList<PractitionerProfileId> results = _store.Values
            .Where(c => tenantIds.Contains(c.TenantId) && c.Status == CollaborationStatus.Active)
            .Select(c => c.ProfileId)
            .Distinct()
            .ToList();
        return Task.FromResult(results);
    }

    public Task AddAsync(StudioCollaboration collaboration, CancellationToken cancellationToken)
    {
        _store[collaboration.Id] = collaboration;
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveChangesCalled = true;
        return Task.CompletedTask;
    }
}
