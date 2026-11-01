// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence;

public sealed class ScheduleSlotEndLookup : IScheduleSlotEndLookup
{
    private readonly SchedulingDbContext _db;

    public ScheduleSlotEndLookup(SchedulingDbContext db) => _db = db;

    public async Task<IReadOnlyDictionary<ScheduleSlotId, DateTimeOffset>> GetEndsAsync(
        IReadOnlyCollection<ScheduleSlotId> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
            return new Dictionary<ScheduleSlotId, DateTimeOffset>();

        var wanted = ids.Distinct().ToList();
        var rows = await _db.ScheduleSlots
            .AsNoTracking()
            .Where(s => wanted.Contains(s.Id))
            .Select(s => new { s.Id, s.ScheduledRange.EndUtc })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.ToDictionary(r => r.Id, r => r.EndUtc);
    }
}
