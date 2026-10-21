// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence;

public sealed class SlotHostingRequestTitleLookup : ISlotHostingRequestTitleLookup
{
    private readonly SchedulingDbContext _db;

    public SlotHostingRequestTitleLookup(SchedulingDbContext db) => _db = db;

    public async Task<IReadOnlyDictionary<SlotHostingRequestId, string>> GetTitlesAsync(
        IReadOnlyCollection<SlotHostingRequestId> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
            return new Dictionary<SlotHostingRequestId, string>();

        var wanted = ids.Distinct().ToList();
        var rows = await _db.SlotHostingRequests
            .AsNoTracking()
            .Where(r => wanted.Contains(r.Id))
            .Select(r => new { r.Id, r.Title })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.ToDictionary(r => r.Id, r => r.Title);
    }
}
