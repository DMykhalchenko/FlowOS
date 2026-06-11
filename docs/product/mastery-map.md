# Mastery Map — Competence by Discipline (addendum to Trust Economy)

Trace ID: TRC-MASTERY-MAP-001
Related: TRC-TRUST-ECONOMY-001, TRC-PRACTITIONER-FIRST-001, TRC-DESIGN-PHILOSOPHY-001
Status: Concept agreed — some mechanics OPEN (see end). Does not override any
trust-economy.md invariant.

---

## Why this document

`trust-economy.md` defines Довіра, acts, Щаблі, and the 7 constitutional
invariants. This addendum refines how mastery is *represented* — as a colour map
of competence across disciplines — without changing any invariant. Where it
touches the Щаблі model (DEC-026), it does so as a proposed refinement, flagged
for discussion, not as a settled replacement.

If anything here appears to conflict with a trust-economy invariant, the
invariant wins and this document is wrong.

---

## Settled concept

### Mastery is a map, not a ladder
A practitioner's mastery is not a single linear score. It is a distribution of
competence across the disciplines they practise. One practitioner is deep in
restorative/still work, another in dynamic/strong work; the profile shows this
rather than collapsing it to one rank.

### Disciplines carry an element (internal clustering)
Each `PractitionerDiscipline` is associated with one of five element clusters
(an internal five-element logic). The clustering assigns a colour family to
related disciplines. **The element system is internal**: element names and glyphs
are never surfaced in the UI. Users see discipline names and colours only.

Cluster → colour family (muted, washi-harmonised — see design-concept.md):
- Wood family — dynamic/flowing disciplines (e.g. Vinyasa, Flow, Mobility)
- Fire family — strong/expressive (e.g. Power, Dance, Hot)
- Earth family — grounding/aligning (e.g. Hatha, Alignment)
- Metal family — precise/structural (e.g. Pilates, Barre)
- Water family — still/restorative (e.g. Yin, Restore, Meditation)

Exact discipline→cluster mapping is a data table (see OPEN items).

### Two sources, two visual channels
Mastery in a discipline is fed by two distinct things, shown as two channels:
- **Recognition** — Довіра earned through shared acts in that discipline →
  expressed as colour **saturation** (deeper colour = more recognised).
- **Practice** — repetitions (acts performed) in that discipline →
  expressed as **glow / aura intensity** (stronger glow = more practiced).

This keeps both honest and distinguishable: a practitioner recognised early reads
differently from one who has practiced long but is newly trusted. Both derive
from the act ledger — consistent with invariant #1 (acts only) and #6 (derived,
never stored).

### The aura
Behind the avatar, the practitioner's elements blend into a soft aura that bleeds
into the page background — the profile is coloured by the character of their
practice. Static (no animation), per design-philosophy principle 4.

### Довіра remains the base unit
Довіра is unchanged and irreducible. Saturation is a function of Довіра within a
discipline. The map is a *view* over Довіра + repetitions, not a new currency.

---

## Щаблі become per-discipline (proposed refinement of DEC-026)

The Щаблі ladder (Намір → Учень → Практик → Майстер → Наставник) is retained,
but applied **per discipline / element** rather than as one global rank. A
practitioner can be Майстер in one discipline and Учень in another. The competence
map is, in effect, the grid of per-discipline Щаблі rendered as colour + glow.

This refines DEC-026 (does not discard it): the named stages stay; their scope
becomes multi-dimensional.

### A note on "Учень" and relational roles (PARTIALLY OPEN)
Discussion surfaced a relational reading of the ladder that needs more work
before it is settled:
- "Учень" as *steadily-trusting* — a role defined by a sustained count of trust
  acts toward a practitioner (the student side), distinct from "Учень" as the
  early stage of a practitioner's own path.
- A proposed integrity invariant: **"an Учень cannot have an Учень"** — the
  steadily-trusting role is a leaf in the trust chain; it cannot simultaneously
  be a mentorship node. This guards the trust graph against cycles and false
  mentorship.
- "Наставник" (top stage) as *derived from having учні* — mentorship recognised
  from acts, not self-declared (consistent with invariant #1).

These readings are promising and align with the existing "Student Довіра — the
collective threshold" section of trust-economy.md, but the exact reconciliation
between (a) Щаблі-as-practitioner-path and (b) Учень-as-relational-role is NOT
settled. See OPEN items. Until resolved, implementation should treat per-discipline
Щаблі as the working model and NOT hard-code relational mentorship mechanics.

---

## Invariant check (this addendum vs trust-economy.md)

| Invariant | Status under mastery map |
|---|---|
| 1 Acts only | ✅ colour & glow derive from act-fed Довіра + repetitions |
| 2 Shared act required | ✅ unchanged; map consumes existing act data |
| 3 Actors only, no system subjectivity | ✅ map renders facts; assigns no trust itself |
| 4 Non-convertibility | ✅ map is a view, grants nothing purchasable |
| 5 Non-negative | ✅ saturation floors at the discipline's zero |
| 6 Immutable ledger / derived balance | ✅ per-discipline Щаблі derived, not stored mutable |
| 7 Privacy by default | ✅ map shows aggregated colour/stage, never raw acts of others |

No invariant is altered. If implementation finds a conflict, stop and raise it.

---

## Visual canon (see design-concept.md / ui-system-spec.md)
- Element colours muted, washi-harmonised; isolated from functional colours
  (bamboo-green action, ochre warning) by context and reduced saturation.
- Competence map lives in its own block / aura, not mixed with action controls.
- Static. No animation on this persistent element.
- 忍 brand seal does NOT use element colours — brand and mastery-map are distinct
  visual roles.

---

## OPEN — to discuss before implementation

These are deliberately left open; closing them is a future session, not a blocker
for documenting the settled concept above.

1. **Discipline → element cluster mapping table.** Who owns it, is it fixed or
   extensible, how are new disciplines assigned a cluster.
2. **"Учень as relational role" vs "Учень as practitioner stage."** Exact
   reconciliation with DEC-026. Does the relational chain exist as derived
   projection only (preferred, invariant-safe) or as something more.
3. **"An Учень cannot have an Учень" invariant.** Confirm wording, scope, and
   where it is enforced (projection-level integrity rule).
4. **Наставник derivation.** Precise definition of "has учні" as a derived fact
   from the ledger; threshold and recency.
5. **Saturation & glow formulas.** How Довіра maps to saturation steps; how
   repetition count maps to glow intensity; per-discipline normalisation.
6. **Repetition counting.** Does `TrustLedgerEntry` need a discipline tag to
   attribute repetitions per discipline (see practitioner-infrastructure-spec
   OPEN note). Likely yes — flagged there too.
7. **Threshold values.** Per-discipline Щабель thresholds — community-governed
   per DEC-027, same as global thresholds were.

---

## View filtering (settled — from human-first model)

The у-сін element taxonomy defined here drives view and feed filtering across all facets:

- A user selects one or more elements in the onboarding wizard and can change them later.
- These selections filter the Student discovery feed, the Practitioner studio-browsing feed,
  and the Studio practitioner-browsing feed.
- Within a selected element, the user can further filter by specific discipline.
- This applies uniformly across all three facets (Student / Practitioner / Studio).

Implementation note: the element/discipline taxonomy defined in this document (discipline →
element cluster mapping) is the data source for the element picker in the onboarding wizard
and the shell-level filter. The discipline mapping (OPEN item 1 below) must be authored
before the wizard and filter can be implemented.

See human-first-model-spec.md §HF-7 and onboarding-spec.md §Step 1.

---

## Required synchronised edits (so docs don't drift)

When the OPEN items close, these must update together:
- `trust-economy.md` — Щаблі section gains per-discipline scope; cross-ref here.
- `practitioner-first-blueprint.md` — `PractitionerDiscipline` gains element;
  Щабель/`MilestoneTier` becomes per-discipline.
- `practitioner-infrastructure-spec.md` — `TrustLedgerEntry` likely gains a
  discipline reference; `TrustMilestone` scope per-discipline.
- `decision-log.md` — DEC-026 annotated "refined per-discipline; see TRC-MASTERY-MAP-001".
- `design-concept.md` / `ui-system-spec.md` — element palette + competence map component.

Until then, these docs remain as-is and this addendum is the single place the
refinement is described.
