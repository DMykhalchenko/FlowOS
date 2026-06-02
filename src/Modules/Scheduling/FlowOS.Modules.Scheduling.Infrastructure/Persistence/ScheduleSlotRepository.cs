using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence;

public sealed class ScheduleSlotRepository : IScheduleSlotRepository
{
    private readonly SchedulingDbContext _db;

    public ScheduleSlotRepository(SchedulingDbContext db) => _db = db;

    public Task<ScheduleSlot?> FindAsync(ScheduleSlotId id, TenantId tenantId, CancellationToken cancellationToken)
        => _db.ScheduleSlots
              .FirstOrDefaultAsync(s => s.Id == id && s.TenantId == tenantId, cancellationToken);

    public Task<IReadOnlyList<ScheduleSlot>> GetByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
        => _db.ScheduleSlots
              .Where(s => s.TenantId == tenantId)
              .ToListAsync(cancellationToken)
              .ContinueWith(t => (IReadOnlyList<ScheduleSlot>)t.Result, TaskScheduler.Default);

    public Task AddAsync(ScheduleSlot slot, CancellationToken cancellationToken)
    {
        _db.ScheduleSlots.Add(slot);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
