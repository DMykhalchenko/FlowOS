// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Scheduling;

// DEC-377 / #8294, slice 2 — the data side: «what is this person to which occurrences between these two moments».
//
// Three sources, each one keyed lookup, no assembly of modules per row:
//   · the stored personal relations (leads, booked, queued) — ONE query by person and period;
//   · the occurrences of the spaces the person owns or administers — the edge «person → space», then that space's slots for the period;
//   · the public occurrences of what the person follows — the follow edges (a follow is never a row per occurrence).
// Merged by occurrence into one row each. A class the person already has as their own is not marked as followed as well (22m): one row, by
// their own relation.
//
// Lives in Web because it reads the edges of two modules; a Web-layer client in front of it must open a fresh scope per call (ADR-0014).
internal sealed class PersonOccurrenceReader
{
    // «Усі» (the default) is every role but «Стежу», which is off until chosen.
    public const PersonOccurrenceRoles EveryRole = PersonOccurrenceRoles.Teaching | PersonOccurrenceRoles.OwnSpace | PersonOccurrenceRoles.Attending;

    private readonly IPersonOccurrenceRelationRepository _relations;
    private readonly ISpaceAuthority _spaces;
    private readonly IScheduleSlotRepository _slots;
    private readonly IFollowedOccurrences _followed;

    public PersonOccurrenceReader(
        IPersonOccurrenceRelationRepository relations, ISpaceAuthority spaces, IScheduleSlotRepository slots, IFollowedOccurrences followed)
    {
        _relations = relations;
        _spaces = spaces;
        _slots = slots;
        _followed = followed;
    }

    // `roles` is the «Роль» filter: an occurrence is in when ANY of its relations is among the chosen ones. None means «Усі».
    public async Task<IReadOnlyList<PersonOccurrence>> GetAsync(
        PlatformActorId actor, DateTimeOffset fromUtc, DateTimeOffset toUtc, PersonOccurrenceRoles roles, CancellationToken cancellationToken)
    {
        var chosen = roles == PersonOccurrenceRoles.None ? EveryRole : roles;
        var rows = new Dictionary<Guid, PersonOccurrence>();

        foreach (var row in await _relations.ListByActorAndPeriodAsync(actor, fromUtc, toUtc, cancellationToken).ConfigureAwait(false))
            rows[row.SlotId.Value] = new PersonOccurrence(row.SlotId.Value, row.StartUtc, row.Flags, InOwnSpace: false, Follows: false);

        // The edges are only read for a role the filter asks for: a person who looks at «Відвідую» does not pay for their spaces' calendars.
        if (chosen.HasFlag(PersonOccurrenceRoles.OwnSpace))
        {
            foreach (var space in await _spaces.GetSpacesOfAsync(actor, cancellationToken).ConfigureAwait(false))
            {
                foreach (var slot in await _slots.GetActiveByTenantAndDateRangeAsync(space, fromUtc, toUtc, cancellationToken).ConfigureAwait(false))
                {
                    // A draft is nobody's class yet, in the space's calendar or anywhere.
                    if (slot.Status == ScheduleSlotStatus.Draft || slot.TimeRange is not { } range)
                        continue;

                    rows[slot.Id.Value] = rows.TryGetValue(slot.Id.Value, out var own)
                        ? own with { InOwnSpace = true }
                        : new PersonOccurrence(slot.Id.Value, range.StartUtc, OccurrenceRelationFlags.None, InOwnSpace: true, Follows: false);
                }
            }
        }

        if (chosen.HasFlag(PersonOccurrenceRoles.Following))
        {
            foreach (var followed in await _followed.ListAsync(actor, fromUtc, toUtc, cancellationToken).ConfigureAwait(false))
            {
                // Already the person's own (leads, booked, in their space): one row, by their own relation.
                if (rows.ContainsKey(followed.SlotId))
                    continue;

                rows[followed.SlotId] = new PersonOccurrence(followed.SlotId, followed.StartUtc, OccurrenceRelationFlags.None, InOwnSpace: false, Follows: true);
            }
        }

        return rows.Values
            .Where(o => (o.Roles & chosen) != PersonOccurrenceRoles.None)
            .OrderBy(o => o.StartUtc)
            .ThenBy(o => o.SlotId)
            .ToList();
    }
}
