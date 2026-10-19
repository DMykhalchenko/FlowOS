// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Attendance.Infrastructure.Persistence;

public sealed class ActOccurrenceSlotLookup : IActOccurrenceSlotLookup
{
    private readonly AttendanceDbContext _db;

    public ActOccurrenceSlotLookup(AttendanceDbContext db) => _db = db;

    public async Task<IReadOnlyDictionary<ActOccurrenceId, Guid>> GetSlotIdsAsync(
        IReadOnlyCollection<ActOccurrenceId> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
            return new Dictionary<ActOccurrenceId, Guid>();

        var wanted = ids.Distinct().ToList();
        var rows = await _db.ActOccurrences
            .AsNoTracking()
            .Where(o => wanted.Contains(o.Id))
            .Select(o => new { o.Id, o.SlotId })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.ToDictionary(r => r.Id, r => r.SlotId.Value);
    }
}
