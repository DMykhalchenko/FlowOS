// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

public interface IRecurringScheduleRepository
{
    Task<RecurringSchedule?> FindAsync(RecurringScheduleId id, TenantId tenantId, CancellationToken cancellationToken);
    Task AddAsync(RecurringSchedule schedule, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
