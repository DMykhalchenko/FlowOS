// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence;

public sealed class HallNameLookup : IHallNameLookup
{
    private readonly SchedulingDbContext _db;

    public HallNameLookup(SchedulingDbContext db) => _db = db;

    public async Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(
        IReadOnlyCollection<Guid> hallIds, CancellationToken cancellationToken)
    {
        if (hallIds.Count == 0)
            return new Dictionary<Guid, string>();

        var wanted = hallIds.Distinct().Select(id => new HallId(id)).ToList();
        var rows = await _db.Halls
            .AsNoTracking()
            .Where(h => wanted.Contains(h.Id))
            .Select(h => new { h.Id, h.Name })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.ToDictionary(r => r.Id.Value, r => r.Name);
    }
}
