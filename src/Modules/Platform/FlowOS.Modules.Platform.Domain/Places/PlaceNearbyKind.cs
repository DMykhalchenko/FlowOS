// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Places;

// What a space says is near it (D16-S3 «Поруч», DEC-229 item 2): the EXTERNAL places — the metro and the shelter (owner, 2026-10-20, DEC-371). Parking is not here: it is
// the D48 amenity «Парковка — безкоштовна / платна», one fact in one place. Persisted by NAME in the stored shape, so reordering is safe; a new value goes at the end, and
// a number that was given is never reused — 2 was `Parking` for the hour #8124 shipped it, and a stored row that still names it reads as unknown and is dropped.
public enum PlaceNearbyKind
{
    Metro = 1,

    // 2 — retired, see above.

    // «Укриття» as a place the people of the space can reach: a distance in metres or «у будівлі» / «у дворі». The shelter's walking minutes and the alarm rule are
    // the amenity of step 4 (DEC-359) — how far, and what the class does; this is where it is on the map of the neighbourhood.
    Shelter = 3,
}
