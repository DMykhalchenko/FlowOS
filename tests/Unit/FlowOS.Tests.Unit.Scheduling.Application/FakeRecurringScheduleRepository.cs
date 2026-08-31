using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Tests.Unit.Scheduling.Application;

internal sealed class FakeRecurringScheduleRepository : IRecurringScheduleRepository
{
    private readonly List<RecurringSchedule> _store = [];

    public Task<RecurringSchedule?> FindAsync(RecurringScheduleId id, TenantId tenantId, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(r => r.Id == id && r.TenantId == tenantId));

    public Task<bool> ExistsForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, CancellationToken cancellationToken)
        => Task.FromResult(_store.Any(r => r.TenantId == tenantId && r.InstructorId == instructorId));

    public Task AddAsync(RecurringSchedule schedule, CancellationToken cancellationToken)
    {
        _store.Add(schedule);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
