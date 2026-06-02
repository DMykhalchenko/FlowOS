using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Tests.Unit.Scheduling.Application;

internal sealed class FakeScheduleSlotRepository : IScheduleSlotRepository
{
    private readonly List<ScheduleSlot> _store = [];

    public Task<ScheduleSlot?> FindAsync(ScheduleSlotId id, TenantId tenantId, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(s => s.Id == id && s.TenantId == tenantId));

    public Task<IReadOnlyList<ScheduleSlot>> GetByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<ScheduleSlot>>(_store.Where(s => s.TenantId == tenantId).ToList());

    public Task AddAsync(ScheduleSlot slot, CancellationToken cancellationToken)
    {
        _store.Add(slot);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
