// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence;

public sealed class TenantTaughtDisciplinesReader : ITenantTaughtDisciplinesReader
{
    private readonly SchedulingDbContext _db;

    public TenantTaughtDisciplinesReader(SchedulingDbContext db) => _db = db;

    public async Task<IReadOnlyList<string>> GetAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        var names = await _db.ScheduleSlots
            .AsNoTracking()
            .Where(s => s.TenantId == tenantId
                && s.Status != ScheduleSlotStatus.Draft && s.Status != ScheduleSlotStatus.Cancelled
                && s.Discipline != null && s.Discipline != string.Empty)
            .Select(s => s.Discipline!)
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. names.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.OrdinalIgnoreCase)];
    }
}
