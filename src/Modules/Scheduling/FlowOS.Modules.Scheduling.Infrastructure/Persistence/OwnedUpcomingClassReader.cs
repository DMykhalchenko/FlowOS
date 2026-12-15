// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence;

public sealed class OwnedUpcomingClassReader : IOwnedUpcomingClassReader
{
    private readonly SchedulingDbContext _db;

    public OwnedUpcomingClassReader(SchedulingDbContext db) => _db = db;

    public async Task<OwnedUpcomingClass?> GetSoonestAsync(PlatformActorId owner, IReadOnlyCollection<Guid> slotIds, DateTimeOffset after, CancellationToken cancellationToken)
    {
        if (slotIds.Count == 0)
            return null;

        var wanted = slotIds.Distinct().Select(id => new ScheduleSlotId(id)).ToList();
        var ownerId = owner.Value;
        var rows = await _db.ScheduleSlots
            .AsNoTracking()
            .Where(s => wanted.Contains(s.Id)
                && s.Owner.Kind == SlotOwnerKind.Practitioner && s.Owner.Id == ownerId
                && s.Status != ScheduleSlotStatus.Draft && s.Status != ScheduleSlotStatus.Cancelled
                && s.TimeRange != null && s.TimeRange.Value.StartUtc > after)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows
            .OrderBy(s => s.ScheduledRange.StartUtc)
            .Select(s => new OwnedUpcomingClass(s.Id.Value, s.Title, s.ScheduledRange.StartUtc, s.Location, s.Format != ClassFormat.InPerson))
            .FirstOrDefault();
    }
}
