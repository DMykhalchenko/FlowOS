// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Places;

// What a space says is near it at INPUT (D16-S3 «Поруч», DEC-229 item 2): the EXTERNAL places — today the metro (owner, 2026-10-21, DEC-371). Neither the shelter nor
// the parking is here: the shelter is entered ONCE, on step 4 «Під час тривоги» (minutes on foot, DEC-359), and the card's line «Поруч: укриття 3 хв · метро …» (D16-A1) is
// composed from both; the parking is the D48 amenity «Парковка — безкоштовна / платна». Persisted by NAME in the stored shape, so reordering is safe; a new value goes at
// the end, and a number that was given is never reused — 2 was `Parking` and 3 was `Shelter` (each lived a day; `Shelter` was written by the step-3 screen on staging, test data only, never on production); a stored row that
// still names either reads as an unknown kind and is dropped.
public enum PlaceNearbyKind
{
    Metro = 1,
}
