// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence;

public sealed class ScheduleSlotTitleLookup : IScheduleSlotTitleLookup
{
    private readonly SchedulingDbContext _db;

    public ScheduleSlotTitleLookup(SchedulingDbContext db) => _db = db;

    public async Task<IReadOnlyDictionary<ScheduleSlotId, string>> GetTitlesAsync(
        IReadOnlyCollection<ScheduleSlotId> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
            return new Dictionary<ScheduleSlotId, string>();

        var wanted = ids.Distinct().ToList();
        var rows = await _db.ScheduleSlots
            .AsNoTracking()
            .Where(s => wanted.Contains(s.Id))
            .Select(s => new { s.Id, s.Title })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.ToDictionary(r => r.Id, r => r.Title);
    }
}
