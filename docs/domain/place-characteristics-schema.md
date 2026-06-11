# Place-Characteristics Schema

Trace ID: TRC-PLACE-SCHEMA-001
Status: Schema structure settled. Full field list = authoring work (Epic #452 or M5 task).
Related:
- human-first-model-spec.md (TRC-HUMAN-FIRST-SPEC-001) — §HF-5 (source)
- personas-human-first.md (TRC-PERSONAS-HF-001) — Studio and Practitioner facets
- bounded-contexts.md — place/venue will live in Studio or a dedicated Place context

---

## Purpose

One shared vocabulary of place properties drives two surfaces:
1. **Studio declares** — the Studio human describes their space when setting up/editing it.
2. **Practitioner expects** — the Practitioner specifies what they need from a space.

The system matches Practitioner expectations against Studio declarations to surface suitable
Studios in a Practitioner's feed and to guide Intent (Намір) matching.

---

## Design principles

- **Symmetric schema.** Every property has both a declaration form (Studio fills in)
  and an expectation form (Practitioner filters on). The field set is shared.
- **Practitioner declares expectations, not requirements.** "Expectations" is the correct
  framing — they express what would work for the practice, not hard requirements that
  block the system. Practitioners and Studios negotiate; the system surfaces matches and
  mismatches; humans decide.
- **Studio declares facts about the space.** Accuracy is the Studio's responsibility and
  is a trust-bearing act: a Studio that misrepresents its space is subject to participant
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
| **Disciplines welcomed** | Multi-select from the discipline taxonomy | The Practitioner's own disciplines (already on their profile) | System matches Practitioner's disciplines against Studio's welcomed disciplines. |

---

## Open field list (authoring — Epic #452)

The core properties above are settled. The following require authoring before implementation:

- Full discipline taxonomy (already needed for mastery-map.md; this schema references it).
- Equipment fields: mats available, props, sound system, projector/screen, etc.
- Outdoor / public space variant: how the schema applies when there is no fixed venue.
- Time-based properties: days/hours the space is available, minimum booking duration.
- Pricing / cost fields: whether the Studio charges for space use and on what basis.
  (Relates to trust-economy multiplier: free space = altruistic act × M > 1.0.)
- Privacy / recording: whether the session may be recorded.

---

## Implementation notes

- The schema is shared data — likely lives in a `Place` value object or a dedicated `Place`
  context if the Studio bounded context grows large enough.
- The Practitioner's expectations (the "expects" side) are likely stored on the Practitioner
  facet / `PractitionerProfile` as preferences, not as a separate aggregate.
- Matching is a read-model concern (query/feed filtering), not a hard constraint that blocks
  intent matching — it surfaces suitable spaces, not the only permitted spaces.
