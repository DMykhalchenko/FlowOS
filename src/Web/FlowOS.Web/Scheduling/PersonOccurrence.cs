// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Scheduling;

// DEC-377 / #8294 — the values of the «Роль» filter (board RoleFilter): «Викладаю · Мій простір · Відвідую · Стежу». Also what a row can be.
// Persisted nowhere; a value here is free to change, but the order says which relation labels an occurrence that has several.
[Flags]
public enum PersonOccurrenceRoles
{
    None = 0,
    Teaching = 1,
    OwnSpace = 2,
    Attending = 4,
    Following = 8,
}

// One occurrence of a person's, once: the relations they have to it, and the strongest of them (leads → space → booked → queue → follow)
// that labels the row. Ids and a start only — the view joins what it draws; slice 3 decides which fields each relation may see.
public sealed record PersonOccurrence(Guid SlotId, DateTimeOffset StartUtc, OccurrenceRelationFlags Personal, bool InOwnSpace, bool Follows)
{
    public PersonOccurrenceRoles Roles =>
        (Personal.HasFlag(OccurrenceRelationFlags.Leads) ? PersonOccurrenceRoles.Teaching : 0)
        | (InOwnSpace ? PersonOccurrenceRoles.OwnSpace : 0)
        | (Personal.HasFlag(OccurrenceRelationFlags.Booked) || Personal.HasFlag(OccurrenceRelationFlags.Waitlisted) ? PersonOccurrenceRoles.Attending : 0)
        | (Follows ? PersonOccurrenceRoles.Following : 0);

    public PersonOccurrenceRoles Strongest => Roles switch
    {
        var r when r.HasFlag(PersonOccurrenceRoles.Teaching) => PersonOccurrenceRoles.Teaching,
        var r when r.HasFlag(PersonOccurrenceRoles.OwnSpace) => PersonOccurrenceRoles.OwnSpace,
        var r when r.HasFlag(PersonOccurrenceRoles.Attending) => PersonOccurrenceRoles.Attending,
        var r when r.HasFlag(PersonOccurrenceRoles.Following) => PersonOccurrenceRoles.Following,
        _ => PersonOccurrenceRoles.None,
    };
}
