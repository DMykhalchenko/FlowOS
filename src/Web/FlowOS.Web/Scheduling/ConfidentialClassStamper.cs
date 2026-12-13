// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Web.Scheduling;

// D52-X10b (#7673, layers 8–9) — the two sweeps that keep «confidential by default» a property of the state: the classes of a confidential discipline, and the classes of a leader who declared one of the audiences that are. Both
// only turn the stamp on (never off, and only where the leader owns the data — ConfidentialDefaultStamp), so they are safe to repeat and safe next to the stamp the handlers write.
internal sealed class ConfidentialClassStamper(SchedulingDbContext db, IConfidentialClassDefaults defaults)
{
    private const int PageSize = 200;

    // Every unstamped class whose discipline is one of the given (lower-cased) names. A class the rule does not reach (a space's own) stays in the filter, so the page skips past those instead of reading them again.
    public async Task<int> StampDisciplinesAsync(IReadOnlyCollection<string> lowerCaseNames, CancellationToken cancellationToken)
    {
        if (lowerCaseNames.Count == 0)
            return 0;

        var stamped = 0;
        var skipped = 0;
        while (true)
        {
            var page = await db.ScheduleSlots
                .Where(s => !s.ConfidentialByDefault && s.Discipline != null && lowerCaseNames.Contains(s.Discipline.ToLower()))
                .OrderBy(s => s.Id)
                .Skip(skipped)
                .Take(PageSize)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            if (page.Count == 0)
                return stamped;

            foreach (var slot in page)
            {
                await ConfidentialDefaultStamp.ApplyAsync(slot, defaults, cancellationToken).ConfigureAwait(false);
                if (slot.ConfidentialByDefault)
                    stamped++;
                else
                    skipped++;
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    // Every unstamped class marked for an audience that makes it confidential (#7671). The audiences are one converted column EF cannot compare, so the database picks in SQL the rows marked for one of those audiences; a neutral mark is never read.
    public async Task<int> StampClassAudiencesAsync(CancellationToken cancellationToken)
    {
        var marked = (await db.Database
                .SqlQueryRaw<Guid>("SELECT id AS \"Value\" FROM scheduling.schedule_slots WHERE audiences ?| {0} AND NOT confidential_by_default", [AudienceCatalogue.ConfidentialByDefault.ToArray()])
                .OrderBy(id => id)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .Select(id => new ScheduleSlotId(id))
            .ToList();
        if (marked.Count == 0)
            return 0;

        var slots = await db.ScheduleSlots
            .Where(s => marked.Contains(s.Id) && s.Owner.Kind == SlotOwnerKind.Practitioner)
            .OrderBy(s => s.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        foreach (var slot in slots)
            await ConfidentialDefaultStamp.ApplyAsync(slot, defaults, cancellationToken).ConfigureAwait(false);

        var stamped = slots.Count(s => s.ConfidentialByDefault);
        if (stamped > 0)
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return stamped;
    }

    // Every unstamped class this person owns and leads: the audience they declared is what the answer reads.
    public async Task<int> StampLeaderAsync(Guid leaderActorId, CancellationToken cancellationToken)
    {
        var slots = await db.ScheduleSlots
            .Where(s => !s.ConfidentialByDefault && s.Owner.Kind == SlotOwnerKind.Practitioner && s.Owner.Id == leaderActorId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        foreach (var slot in slots)
            await ConfidentialDefaultStamp.ApplyAsync(slot, defaults, cancellationToken).ConfigureAwait(false);

        var stamped = slots.Count(s => s.ConfidentialByDefault);
        if (stamped > 0)
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return stamped;
    }
}
