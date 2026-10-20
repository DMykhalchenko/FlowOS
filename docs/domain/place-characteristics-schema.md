# Place-Characteristics Schema

Trace ID: TRC-PLACE-SCHEMA-001
Status: Schema structure settled; only `DisciplinesWelcomed` is implemented (#1235). The
rest of the field list below (equipment, outdoor/public variant, time-based, pricing,
privacy/recording) is still genuinely unauthored (verified against
`PlaceCharacteristicsDto` 2026-08-19) — the substance of "pending" holds. The routing
pointer is stale: Epic #452 (referenced below) is CLOSED (2026-06-05); this authoring
work needs a live tracking issue, not that epic.
Related:
- human-first-model-spec.md (TRC-HUMAN-FIRST-SPEC-001) — §HF-5 (source)
- personas-human-first.md (TRC-PERSONAS-HF-001) — Host and Teacher facets
- bounded-contexts.md — place/venue will live in Studio or a dedicated Place context
- authorization-model.md (TRC-AUTHZ-001) — facet identity model (DISC-011)

---

## Purpose

One shared vocabulary of place properties drives two surfaces:
1. **Host-facet declares** — the Host describes their space when setting up/editing it.
2. **Teacher-facet expects** — the Teacher (Practitioner) specifies what they need from a space.

The system surfaces suitable places by matching Teacher-facet expectations against Host-facet
declarations to guide Intent (Намір) matching.

**host==teacher collapse:** when a Teacher operates their own space, both facets are active
on one person. In this case there is no system match to perform — the place is simply the
Teacher's own. The schema still applies for profile completeness and discovery.

**Address and NAP home:** geographic address (Location field) belongs to the Host-facet
(the entity responsible for the place). For org-studios, the Tenant aggregate carries
org-level NAP (Name/Address/Phone) for SEO/local-business schema — this is authoritative
for the `LocalBusiness` JSON-LD schema emitted by `JsonLdSchemas.cs`. For a solo host-person
(teacher in own space with no org-Tenant), address lives on the Host-facet/place value object.
Do not break the existing SEO `LocalBusiness` path — it remains sourced from the Tenant NAP
for org contexts.

---

## Design principles

- **Symmetric schema.** Every property has both a declaration form (Host-facet fills in)
  and an expectation form (Teacher-facet filters on). The field set is shared.
- **Teacher-facet declares expectations, not requirements.** "Expectations" is the correct
  framing — they express what would work for the practice, not hard requirements that
  block the system. Teachers and Hosts negotiate; the system surfaces matches and
  mismatches; humans decide.
- **Host-facet declares facts about the space.** Accuracy is the Host's responsibility and
  is a trust-bearing act: a Host that misrepresents their space is subject to participant
  trust signals.

---

## Core properties (settled)

| Property | Studio declares | Practitioner expects | Notes |
|---|---|---|---|
| **Capacity** | Maximum number of participants (integer) | Minimum / approximate number needed | Must accommodate the practice size. |
| **Noise / acoustics** | `noise_permitted: bool` and `acoustics: enum` (silent / low / medium / loud) | `noise_required: bool` | Some practices (meditation) need silence; some (dance, dynamic yoga) need to be able to make noise. |
| **Accessibility** | `step_free: bool`, `ramp: bool`, `lift: bool`, `accessible_toilet: bool` | `requires_step_free: bool`, `requires_accessible_toilet: bool` | Step-free access and ramp are explicitly required fields — functional inclusion requirement, not optional polish. |
| **Floor type** | `floor: enum` (wood / sprung / mat-covered / carpet / concrete / outdoor) | `floor_preference: enum (multi-select)` | Relevant for impact practices, barefoot disciplines, dance. |
| **Mirrors** | `mirrors: bool` | `requires_mirrors: bool` | Relevant for dance, barre, alignment-focused practices. |
| **Changing / facilities** | `changing_room: bool`, `showers: bool`, `lockers: bool` | `requires_changing: bool` | |
| **Climate** | `heated: bool`, `air_conditioned: bool` | — | Context for hot/heated practices. |
| **Location** | Address / coordinates | City / area / radius | Drives geographic filtering. |
| **Disciplines welcomed** | Multi-select from the discipline taxonomy | The Teacher's own disciplines (already on their profile) | System matches Teacher-facet disciplines against Host-facet welcomed disciplines. Implemented in #1235 — `PlaceCharacteristics.DisciplinesWelcomed` jsonb column, validated via DisciplineTaxonomy at application layer. |

---

## Open field list (authoring — needs a live tracking issue, not Epic #452 (CLOSED))

The core properties above are settled. The following require authoring before implementation:

- Full discipline taxonomy (already needed for the discipline-taxonomy doc — T6-2; this schema references it).
- Equipment fields: mats available, props, sound system, projector/screen, etc.
- Outdoor / public space variant: how the schema applies when there is no fixed venue.
- Time-based properties: days/hours the space is available, minimum booking duration.
- Pricing / cost fields: whether the Host charges for space use and on what basis.
  (Relates to trust-economy multiplier: free space = altruistic act × M > 1.0.
  **DEC-027 note:** the multiplier (M) is defined but forced neutral (M = 1.0) until
  community governance activates it. Forward-only; no retroactive re-pricing. See
  trust-mechanism-spec.md §Weights and invariants.md INV-TRUST-008.)
- Privacy / recording: whether the session may be recorded.

---

## Amenities of a place (ADR-0027, D48, DEC-359)

The conditions of a space are a list of **system amenities** (keys of `config/catalogues/amenities.json`,
read through `ICatalogueReader`) plus up to 10 **own** ones, stored as `jsonb` on `PlaceCharacteristics`
(`amenities`, `own_amenities`). The characteristics belong to the **place** — the tenant — not to a hall.

| Detail kind | Fields | Bounds |
|---|---|---|
| Hours | `Hours` | 1–24 |
| Floor | `Floor` | −3…50 |
| Choice | `Choice` | one of the catalogue's options |
| Shelter | `ShelterWhere`, `ShelterMinutes`, `ShelterOutcome`, `ShelterTransferAfterMinutes`, `ShelterNote` | text ≤ 120; minutes 0–30 (0 = inside the building); outcome `PauseAndShelter` (default) · `ContinueOnSite` · `Cancel`; transfer threshold 1–240, default 45, only for `PauseAndShelter`; note ≤ 300 |

A hall-level override (a nullable set of the same fields on a hall that differs from the place) is
ratified in DEC-359 and **not built**: the place is the default and the only level today.

## Nearby — «Поруч» (D16-S3, DEC-229 item 2, #7344)

What is near the place is a **separate set** from the amenities, stored as `jsonb` on `PlaceCharacteristics` (`nearby`, default `[]`, so a row
that existed before the column reads as «declared nothing»). It is replaced whole by `SetPlaceNearbyCommand`, like the amenities, and read
by `GetPlaceNearbyQuery`; the event is `PlaceNearbyUpdated` (the kinds that were set, the actor).

| Field | Meaning | Bounds |
|---|---|---|
| `Kind` | `Metro = 1`, `Shelter = 3` — by name in storage, numbers written out; **2 was `Parking` and is retired, never reused** (DEC-371) | one row per kind (`place.nearby_duplicate`) |
| `Metres` | the distance in whole metres | 1–20 000 (`place.nearby_metres_invalid`) |
| `Place` | `InBuilding = 1`, `InYard = 2` — «у будівлі», «у дворі»; **shelter only** (a metro is a distance, `place.nearby_place_invalid`) | instead of a distance, never with one (`place.nearby_distance_ambiguous`, `place.nearby_distance_required`) |

**Only external places (owner, 2026-10-20, DEC-371).** «Поруч» holds the metro and the shelter. **Parking is not here**: it is the D48 amenity «Парковка — безкоштовна / платна» — one fact in one place. The `Shelter` here is WHERE the shelter is on the map of the neighbourhood (a distance, or «у будівлі» / «у дворі»); the walking minutes and the alarm rule of the same shelter are the amenity of step 4 (DEC-359) — how far to walk and what the class does. `Parking = 2` shipped for an hour with #8124 and was never written by any screen; the number is retired and a stored row that still names it is dropped on read.

---

## Implementation notes

- The schema is shared data — likely lives in a `Place` value object or a dedicated `Place`
  context if the Studio bounded context grows large enough.
- The Teacher-facet expectations (the "expects" side) are likely stored on the Practitioner
  facet / `PractitionerProfile` as preferences, not as a separate aggregate.
- Matching is a read-model concern (query/feed filtering), not a hard constraint that blocks
  intent matching — it surfaces suitable spaces, not the only permitted spaces.
