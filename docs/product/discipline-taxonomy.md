# Discipline Taxonomy and Practice Qualities Map

Trace ID: TRC-MASTERY-MAP-001
Status: Renamed from mastery-map.md (T6-2, 2026-06-15). Щаблі ("mastery" ladder) removed
per RES-007 (trust ≠ mastery) and DEC-026 annotation. The у-сін discipline taxonomy and
qualities-colour-view are retained and remain the live practice-domain source.
Related: TRC-TRUST-ECONOMY-001, TRC-PRACTITIONER-FIRST-001, TRC-DESIGN-PHILOSOPHY-001
Does not override any trust-economy.md invariant.

---

## Why this document

This document describes the **discipline taxonomy** and the **graphical representation of a
person's practice qualities** — a colour/aura view derived from the act ledger. It does not
define trust milestones or mastery stages; those concepts have been removed from the trust
mechanism (RES-007). Where this document touches the Довіра model, it does so as a pure
read/view layer, consistent with the 7 constitutional invariants.

If anything here appears to conflict with a trust-economy invariant, the invariant wins and
this document is wrong.

---

## Settled concept

### Practice qualities are a map, not a ladder

A person's practice qualities are not a single linear score. They are a distribution of
depth and recognition across the disciplines they practise. One practitioner is deep in
restorative/still work, another in dynamic/strong work; the qualities map shows this
distribution rather than collapsing it to one rank.

### Disciplines carry an element (internal clustering)

Each `PractitionerDiscipline` is associated with one of five element clusters (an internal
five-element logic used for grouping). The clustering assigns a colour family to related
disciplines. **The element system is internal**: element names and glyphs are never
surfaced in the UI. Users see discipline names and colours only.

Cluster → colour family (muted, washi-harmonised — see design-concept.md). The examples are
the entries `config/disciplines/taxonomy.json` actually holds; this list previously named
mappings the data never had (Pilates as Metal, Yin as Water).
- Wood family — flowing, growing (e.g. Vinyasa, Dance, Climbing, Language, Gardening)
- Fire family — strong, expressive, performed (e.g. Power Yoga, Violin, Voice, Boxing, Blacksmithing)
- Earth family — grounding, aligning, made by hand (e.g. Hatha, Pilates, Pottery, Cooking)
- Metal family — precise, still, attentive (e.g. Yin, Meditation, Calligraphy, Chess, Mastering)
- Water family — fluid, soft, yielding (e.g. Mobility, Qigong, Swimming, Aikido)

### The taxonomy is the whole domain of knowledge passed on in person (#5715)

The taxonomy is not movement-only. The landing promises «усе, що передається особисто» — music,
languages, crafts, martial arts, therapy, tutoring — and `AddDisciplineHandler` rejects any name
the taxonomy does not hold (`practitioner.discipline_unknown`), so the list is the product's
real scope. Owner ruling, 2026-09-16, recorded on
[#5715](https://github.com/DMykhalchenko/FlowOS/issues/5715#issuecomment-5696895108):

- **Every discipline carries one of the five elements**, non-movement ones included, assigned by
  the character of the practice using the families above. There is no neutral / no-element case.
- **Curated, not user-extensible.** A new discipline is a PR to `config/disciplines/taxonomy.json`
  with an `element`, a `nameUk` and a `nameEn` (v4; see below). A practitioner-proposal flow would be its own feature.
- **The picker stays a flat searchable list** (see *View filtering*), whatever the length.
- **The landing and the taxonomy cannot drift apart:** `LandingDisciplinesInTaxonomyTests` fails
  when `Home.ScopeTitle` or `Home.ScopeDisciplines` names a discipline the taxonomy lacks (English
  against `name`, Ukrainian against `nameUk`).

### Three levels: direction → family → discipline (taxonomy v4, DEC-353)

`config/disciplines/taxonomy.json` is **v4**. It keeps the flat `disciplines` list (the leaf a pill
holds) and adds a `directions` section so the catalogue filter and «Що викладаю» can navigate
**direction → family → discipline** (D49-D1):

- **Nine directions** (D49-D2): Рух і тіло, Психологічна підтримка, Перша допомога й безпека,
  Реабілітація, Музика, Мистецтво й ремесла, Мови, Розум і дихання, Навички.
- Each discipline now carries `direction`, `family`, `nameEn` (filled for **all** entries —
  previously the English name was the key), and optional `synonyms` for uk/en search
  (D49-D10, e.g. «power yoga» → Віньяса, «violin» → Скрипка).
- **The stored name is still the key and is NOT renamed** (`PractitionerDiscipline`,
  `ScheduleSlot.Discipline`, `DisciplineMastery`); new entries get a `slug` (D49-D11). The
  `element` is unchanged and remains the pill colour (D49-D9).

Scope boundaries of the v4 **content** change (#7667): the readers tolerate the new fields but do
not consume them yet — the direction/family picker is #7668 and search-by-synonyms is a P3 task.
D49-D2 names families only for the first four directions; the other five carry a direction but no
family until the owner defines them (tracked in the file's `_ownerReview`). `taxonomy.json` content
is owner-checked.

### Two sources, two visual channels

Practice quality in a discipline is fed by two distinct things, shown as two channels:
- **Recognition** — Довіра earned through shared acts in that discipline →
  expressed as colour **saturation** (deeper colour = more recognised).
- **Practice** — repetitions (acts performed) in that discipline →
  expressed as **glow / aura intensity** (stronger glow = more practiced).

This keeps both honest and distinguishable: a person recognised early reads differently
from one who has practiced long but is newly trusted.

**The two channels have two different sources (DEC-077).** *Saturation* derives from the act
ledger — invariant #1 (acts only), #6 (derived, never stored). *Glow* does **not**: mastery is
a persisted per-(actor, discipline) counter in its own aggregate, outside the ledger, because
RES-007 forbids merging mastery and trust in one mechanism and because its producer is a
background consumer of completed occurrences, which the ledger prohibits outright
(`trust.system_actor_prohibited`, invariant 3). An earlier revision of this section said both
channels were ledger-derived; that was the glow half of DEC-050, superseded by DEC-077.

### The aura

Behind the avatar, the practitioner's elements blend into a soft aura that bleeds into
the page background — the profile is coloured by the character of their practice. Static
(no animation), per design-philosophy principle 4.

**Visibility (DEC-037 — no public visualisation of the trust system):** only the
**element** channel (discipline colour family) may be public. The **saturation**
(= Довіра, ledger-derived) and **glow** (= repetitions, mastery-derived — DEC-077) channels
are shown **self-only or to relationship participants** (the explicit edge counterpart), never
publicly — aggregated colour only, never a number or raw entries. The visibility rule is
unchanged by DEC-077: a different source does not make mastery a public number.

### Довіра remains the base unit

Довіра is unchanged and irreducible. Saturation is a function of Довіра within a
discipline. The qualities map is a *view* over Довіра + repetitions, not a new currency.

---

## Invariant check

| Invariant | Status under discipline taxonomy / qualities map |
|---|---|
| 1 Acts only | ✅ colour & glow derive from act-fed Довіра + repetitions |
| 2 Shared act required | ✅ unchanged; map consumes existing act data |
| 3 Actors only, no system subjectivity | ✅ map renders facts; assigns no trust itself |
| 4 Non-convertibility | ✅ map is a view, grants nothing purchasable |
| 5 Non-negative | ✅ saturation floors at the discipline's zero |
| 6 Immutable ledger / derived balance | ✅ per-discipline values derived, not stored mutable |
| 7 Privacy by default | ✅ map shows aggregated colour/saturation, never raw acts of others |

No invariant is altered. If implementation finds a conflict, stop and raise it.

---

## Visual canon (see design-concept.md / archetypes.md)

- Element colours muted, washi-harmonised; isolated from functional colours
  (bamboo-green action, ochre warning) by context and reduced saturation.
- Qualities map lives in its own block / aura, not mixed with action controls.
- Static. No animation on this persistent element.
- Brand seal does NOT use element colours — brand and qualities map are distinct
  visual roles.

---

## OPEN — to discuss before implementation

1. ~~**Discipline → element cluster mapping table.** Who owns it, is it fixed or
   extensible, how are new disciplines assigned a cluster.~~ Resolved 2026-09-16 (#5715) — see
   *The taxonomy is the whole domain of knowledge passed on in person*. The table is
   `config/disciplines/taxonomy.json`.
2. **Saturation & glow formulas.** How Довіра maps to saturation steps; how
   repetition count maps to glow intensity; per-discipline normalisation.
3. **Repetition counting.** Does `TrustLedgerEntry` need a discipline tag to
   attribute repetitions per discipline (see practitioner-infrastructure-spec
   OPEN note). Likely yes — flagged there too.

---

## View filtering (revised 2026-08-13 — the user filters by DISCIPLINE, never by element)

The user-facing filter is a **flat, searchable discipline list**. The element taxonomy defined
here still groups and colours it, but it is never the thing a user selects or reads.

- A user selects one or more **disciplines** — in the onboarding gate, and later in settings.
- These selections filter the Student discovery feed, the Practitioner (Teacher-facet)
  studio-browsing feed, and the Studio (Host-facet) practitioner-browsing feed.
- This applies uniformly across all three facets (Student / Teacher / Host).
- Element remains the internal clustering key (see "Disciplines carry an element" above): it
  drives chip **colour** and sort order, and is never rendered as text or as an ARIA label.

Implementation note: at runtime the picker and the shell-level filter read the discipline → element
mapping through `IDisciplineTaxonomyReader`
(`src/BuildingBlocks/FlowOS.BuildingBlocks.Domain/Taxonomy/`, backed by `JsonDisciplineTaxonomyReader`),
not from this document. Element supplies the colour family and the grouping order only. The
authoritative mapping table is `config/disciplines/taxonomy.json` (OPEN item 1, resolved by #5715).

**This section previously described an element picker** ("a user selects one or more elements
in the onboarding wizard", "within a selected element, filter by discipline") and was marked
*settled*. That design was never shipped in that form, and the labelled variant that did ship
on `/practitioners` was removed as a bug — see #4007 and commit `aebcbf8c`, which deleted the
`Directory.Element.*` labels and replaced the two-tier element ring with the flat list above.
The governing rule is `avatar-nebula-ring.md` § *Wu Xing suppression rule*: element names must
never appear in user-facing text, labels, or ARIA attributes, and no element group headings are
shown. `PractitionerDirectoryPageTests.Markup_NeverExposesAnElementName()` enforces it.

See human-first-model-spec.md §HF-7, onboarding-spec.md §Step 1, and
`avatar-nebula-ring.md` § *Wu Xing suppression rule*.

---

## Required synchronised edits (so docs don't drift)

When the OPEN items close, these must update together:
- `place-characteristics-schema.md` — discipline taxonomy reference (already updated to this file).
- `onboarding-spec.md` §Step 1 — discipline picker source (element supplies colour and order only).
- `human-first-model-spec.md` §HF-7 — qualities map reference.
- `docs/domain/decision-log.md` — DEC-026 annotation.

Until then, these docs remain as-is and this document is the single place the
taxonomy and qualities-map concept is described.
