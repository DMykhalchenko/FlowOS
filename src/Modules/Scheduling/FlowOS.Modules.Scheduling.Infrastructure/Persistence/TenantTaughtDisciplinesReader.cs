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
        // A class of two disciplines is two parts (D49-D8, DEC-229): both are taught. An old row has no parts and reads as its one discipline.
        var rows = await _db.ScheduleSlots
            .AsNoTracking()
            .Where(s => s.TenantId == tenantId
                && s.Status != ScheduleSlotStatus.Draft && s.Status != ScheduleSlotStatus.Cancelled)
            .Select(s => new { s.Discipline, s.Parts })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var names = rows
            .SelectMany(r => r.Parts.Select(p => p.Discipline).Append(r.Discipline))
            .Where(n => !string.IsNullOrEmpty(n))
            .Select(n => n!);

        return [.. names.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.OrdinalIgnoreCase)];
    }
}
