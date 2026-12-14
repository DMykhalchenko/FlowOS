// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence;

public sealed class SpaceLedClassReader : ISpaceLedClassReader
{
    private readonly SchedulingDbContext _db;

    public SpaceLedClassReader(SchedulingDbContext db) => _db = db;

    public async Task<IReadOnlyList<LedClassRow>> GetSinceAsync(TenantId tenantId, DateTimeOffset fromUtc, CancellationToken cancellationToken)
    {
        var slots = await _db.ScheduleSlots
            .Where(s => s.TenantId == tenantId
                && s.Status != ScheduleSlotStatus.Draft
                && s.Status != ScheduleSlotStatus.Cancelled
                && s.TimeRange != null
                && s.TimeRange.Value.StartUtc >= fromUtc)
            .OrderBy(s => s.TimeRange!.Value.StartUtc).ThenBy(s => s.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. slots.Select(s => new LedClassRow(s.Discipline, s.TimeRange!.Value.StartUtc, s.InstructorId, s.Owner.Kind, s.Owner.Id))];
    }
}
