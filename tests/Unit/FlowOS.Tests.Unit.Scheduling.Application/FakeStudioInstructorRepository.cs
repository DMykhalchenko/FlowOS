using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Tests.Unit.Scheduling.Application;

internal sealed class FakeStudioInstructorRepository : IStudioInstructorRepository
{
    private readonly List<StudioInstructor> _store = [];

    public Task<StudioInstructor?> FindAsync(StudioInstructorId id, TenantId tenantId, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(i => i.Id == id && i.TenantId == tenantId));

    public Task<IReadOnlyList<StudioInstructor>> GetByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<StudioInstructor>>(
            _store.Where(i => i.TenantId == tenantId && !i.IsArchived).OrderBy(i => i.DisplayName).ToList());

    public Task<IReadOnlyList<StudioInstructor>> GetByLinkedActorIdsAsync(
        IReadOnlyList<PlatformActorId> actorIds, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<StudioInstructor>>(
            _store.Where(i => i.LinkedActorId.HasValue && actorIds.Contains(i.LinkedActorId.Value)).ToList());

    public Task<IReadOnlyList<StudioInstructor>> GetByIdsAsync(
        IReadOnlyList<StudioInstructorId> ids, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<StudioInstructor>>(
            _store.Where(i => ids.Contains(i.Id)).ToList());

    public Task AddAsync(StudioInstructor instructor, CancellationToken cancellationToken)
    {
        _store.Add(instructor);
        return Task.CompletedTask;
    }

    public Task RemoveAsync(StudioInstructor instructor, CancellationToken cancellationToken)
    {
        _store.RemoveAll(i => i.Id == instructor.Id);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
