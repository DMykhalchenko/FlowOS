using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Tests.Unit.Scheduling.Application;

internal sealed class FakeHallRepository : IHallRepository
{
    private readonly List<Hall> _store = [];

    public Task<Hall?> FindAsync(HallId id, TenantId tenantId, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(h => h.Id == id && h.TenantId == tenantId));

    public Task<IReadOnlyList<Hall>> GetByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Hall>>(_store.Where(h => h.TenantId == tenantId).ToList());

    public Task AddAsync(Hall hall, CancellationToken cancellationToken)
    {
        _store.Add(hall);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task DeleteAsync(Hall hall, CancellationToken cancellationToken)
    {
        _store.Remove(hall);
        return Task.CompletedTask;
    }
}
