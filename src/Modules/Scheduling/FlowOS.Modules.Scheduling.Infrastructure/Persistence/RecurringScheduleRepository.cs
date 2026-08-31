// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence;

public sealed class RecurringScheduleRepository : IRecurringScheduleRepository
{
    private readonly SchedulingDbContext _db;

    public RecurringScheduleRepository(SchedulingDbContext db) => _db = db;

    public Task<RecurringSchedule?> FindAsync(RecurringScheduleId id, TenantId tenantId, CancellationToken cancellationToken)
        => _db.RecurringSchedules
              .FirstOrDefaultAsync(r => r.Id == id && r.TenantId == tenantId, cancellationToken);

    public Task<bool> ExistsForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, CancellationToken cancellationToken)
        => _db.RecurringSchedules.AnyAsync(r => r.TenantId == tenantId && r.InstructorId == instructorId, cancellationToken);

    public Task AddAsync(RecurringSchedule schedule, CancellationToken cancellationToken)
    {
        _db.RecurringSchedules.Add(schedule);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
