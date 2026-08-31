// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

public interface IRecurringScheduleRepository
{
    Task<RecurringSchedule?> FindAsync(RecurringScheduleId id, TenantId tenantId, CancellationToken cancellationToken);
    // #4750 — the scoped-delete guard's other half: a recurring series still naming the instructor
    // also refuses the delete, mirroring IScheduleSlotRepository.ExistsForInstructorAsync.
    Task<bool> ExistsForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, CancellationToken cancellationToken);
    Task AddAsync(RecurringSchedule schedule, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
