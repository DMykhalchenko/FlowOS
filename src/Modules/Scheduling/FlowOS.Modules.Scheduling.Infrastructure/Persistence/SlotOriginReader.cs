// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence;

public sealed class SlotOriginReader : ISlotOriginReader
{
    private readonly SchedulingDbContext _db;

    public SlotOriginReader(SchedulingDbContext db) => _db = db;

    public async Task<IReadOnlyDictionary<Guid, SlotOrigin>> GetOriginsAsync(IReadOnlyCollection<Guid> slotIds, CancellationToken cancellationToken)
    {
        if (slotIds.Count == 0)
            return new Dictionary<Guid, SlotOrigin>();

        var wanted = slotIds.Distinct().Select(id => new ScheduleSlotId(id)).ToList();
        var rows = await _db.ScheduleSlots
            .AsNoTracking()
            .Where(s => wanted.Contains(s.Id))
            .Select(s => new { s.Id, OwnerKind = s.Owner.Kind, s.TenantId, s.Format, s.ScheduledRange.StartUtc })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.ToDictionary(r => r.Id.Value, r => new SlotOrigin(r.OwnerKind, r.TenantId?.Value, r.Format, r.StartUtc));
    }
}
