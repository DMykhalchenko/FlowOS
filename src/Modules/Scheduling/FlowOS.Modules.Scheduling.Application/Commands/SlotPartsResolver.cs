// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// DEC-229 item 3 / DEC-384 (#7345) — the boundary half of the parts rules, shared by every command that creates a class with parts: every part's practice belongs to the
// taxonomy (like the class's own does) and every named leader is on THIS studio's roster. The aggregate checks the shape (order, minutes, sum, part 0 = the class); it cannot
// see the taxonomy or the roster. A roster entry belongs to one studio, so a class with no studio names no leader; a caller with no roster to check against fails closed.
internal static class SlotPartsResolver
{
    public static async Task<IReadOnlyList<SlotPart>?> ResolveAsync(
        IReadOnlyList<SlotPartInput>? given,
        TenantId? tenantId,
        IDisciplineTaxonomyReader taxonomy,
        IStudioInstructorRepository? roster,
        CancellationToken cancellationToken)
    {
        if (given is null)
            return null;

        var parts = new List<SlotPart>(given.Count);
        for (var i = 0; i < given.Count; i++)
        {
            var part = given[i];

            if (!string.IsNullOrWhiteSpace(part.Discipline) && !taxonomy.TryGetElement(part.Discipline, out _))
                throw new InvalidOperationException("schedule.discipline_unknown");

            if (part.LeaderId is { } leader)
            {
                if (tenantId is not { } tenant)
                    throw new InvalidOperationException("schedule.part_leader_requires_studio");

                if (roster is null || await roster.FindAsync(leader, tenant, cancellationToken).ConfigureAwait(false) is null)
                    throw new InvalidOperationException("schedule.part_leader_not_on_roster");
            }

            parts.Add(new SlotPart(i, part.Discipline, part.LeaderId, part.Minutes));
        }

        return parts;
    }

    // DEC-229 item 3 (owner 2026-10-28) — each leader is taken for the window of their own part, not for the whole class.
    public static async Task EnsureLeadersFreeAsync(
        IScheduleSlotRepository repository,
        TenantId tenantId,
        DateTimeOffset startUtc,
        IReadOnlyList<SlotPart> parts,
        ScheduleSlotId? excludeSlotId,
        CancellationToken cancellationToken)
    {
        var windowStart = startUtc;
        foreach (var part in parts)
        {
            var windowEnd = windowStart.AddMinutes(part.Minutes);
            if (part.LeaderId is { } leader)
                await SlotAvailabilityGuard.EnsureAvailableAsync(
                    repository, tenantId, windowStart, windowEnd, hallId: null, leader, excludeSlotId, cancellationToken).ConfigureAwait(false);

            windowStart = windowEnd;
        }
    }
}
