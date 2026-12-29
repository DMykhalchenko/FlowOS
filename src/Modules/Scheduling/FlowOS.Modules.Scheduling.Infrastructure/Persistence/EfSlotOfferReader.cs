// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence;

// Cross-tenant BY DESIGN: it is asked about publicly listed slots of every space, and answers with ids and a moment only.
public sealed class EfSlotOfferReader(SchedulingDbContext db) : ISlotOfferReader
{
    public async Task<IReadOnlyList<SlotOffer>> GetAsync(IReadOnlyCollection<Guid> slotIds, CancellationToken cancellationToken)
    {
        var ids = slotIds.Select(id => new ScheduleSlotId(id)).ToList();
        var slots = await db.ScheduleSlots
            .Where(s => ids.Contains(s.Id))
            .OrderBy(s => s.Id)
            .Select(s => new { s.Id, s.RecurrenceGroupId, s.BookingOpenedAtUtc, s.Confidential, s.ConfidentialByDefault })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var groups = slots.Where(s => s.RecurrenceGroupId != null).Select(s => s.RecurrenceGroupId).Distinct().ToList();
        // The whole series, past dates included: a new date of an old series is not a new offer.
        var firstOfGroup = await db.ScheduleSlots
            .Where(s => groups.Contains(s.RecurrenceGroupId) && s.BookingOpenedAtUtc != null)
            .GroupBy(s => s.RecurrenceGroupId)
            .Select(g => new { Group = g.Key, First = g.Min(s => s.BookingOpenedAtUtc) })
            .OrderBy(g => g.Group)
            .ToDictionaryAsync(g => g.Group!.Value, g => g.First, cancellationToken)
            .ConfigureAwait(false);

        // Every date of the series, past ones too: a weekly rhythm is a fact about the whole run, not about the fortnight the notice looks at.
        var startsOfGroup = (await db.ScheduleSlots
                .Where(s => groups.Contains(s.RecurrenceGroupId) && s.TimeRange != null)
                .OrderBy(s => s.Id)
                .Select(s => new { s.RecurrenceGroupId, s.TimeRange!.Value.StartUtc })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .GroupBy(s => s.RecurrenceGroupId!.Value)
            .ToDictionary(g => g.Key, g => SeriesCadence.IsWeekly(g.Select(s => s.StartUtc)));

        return [.. slots.Select(s => s.RecurrenceGroupId is { } group
            ? new SlotOffer(s.Id.Value, group, firstOfGroup.GetValueOrDefault(group), startsOfGroup.GetValueOrDefault(group), s.Confidential || s.ConfidentialByDefault)
            : new SlotOffer(s.Id.Value, s.Id.Value, s.BookingOpenedAtUtc, Confidential: s.Confidential || s.ConfidentialByDefault))];
    }
}
