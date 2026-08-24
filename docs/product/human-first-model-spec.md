# Human-First Model — Platform Specification

Trace ID: TRC-HUMAN-FIRST-SPEC-001
Status: SETTLED at model level. Authoring work remaining — see §Pending below.
Synthesized from: TRC-HUMAN-FIRST-REQ-001 + resolution logs R1–R5 (were archived in `_archive/product/`, deleted in #4348, recoverable via `git log`).
Related:
- product-constitution.md (TRC-CONSTITUTION-001) — ground truth; this spec is consistent with it
- trust-economy.md (TRC-TRUST-ECONOMY-001) — unchanged; act-type additions pending (see §Pending)
- mission.md (TRC-MISSION-001) — "everyone is simultaneously teacher and student; the platform does not fix roles — it records acts"
- personas-human-first.md (TRC-PERSONAS-HF-001) — facet-based persona definitions
- intent-commitment-event-spec.md (TRC-INTENT-EVENT-001) — domain spec for new act-types (Epic #452)
- place-characteristics-schema.md (TRC-PLACE-SCHEMA-001) — shared place vocabulary
- discipline-taxonomy.md (TRC-MASTERY-MAP-001) — discipline/element taxonomy driving view filtering (renamed from mastery-map.md, T6-2)

---

## What this document is

This spec expresses the human-first model in the existing product terms (Practitioner / Studio /
Student) and settles all open model questions from the requirements session. It supersedes the
studio-centric persona model (`personas-and-workflow-journeys.md` — see SUPERSEDED notice there).

**What does NOT change:**
- Code-level type names: `Practitioner`, `Studio`, `Student` — unchanged
- Bounded-context structure and module names — unchanged
- Constitutional invariants (trust-economy.md) — unchanged
- Ukrainian terms in use: Довіра, Намір, Щаблі, Порука — unchanged

**What changes:**
- The conceptual model of what Practitioner / Studio / Student are — from account types to facets
- Studio = human-as-place-owner (not an organization-actor)
- Act-type taxonomy extended with Commitment / Occurrence / Trust-signal acts (authoring work)
- Registration/onboarding reoriented to one person, facet switcher, у-сін wizard
- Studio-internal roles (StudioAdmin, Receptionist) reframed as delegated helpers

---

## HF-1 — Facet model

### Core principle
Practitioner / Studio / Student are **three facets of one person** — not account types,
not separate role buckets. One `UserAccount` may simultaneously hold all three facets.

- **Facet** = a state of the person with its own capabilities, dashboard, and public surface.
- Identity, brand, and Довіра belong to **the person**, and are visible across all their facets.
- Switching between facets is done via a shell-level facet switcher / toggle.
- The same component interface applies across facets; only content/data differs, never layout.

### Studio = human, not organization
Studio is a **person who provides a space** — not an organization-actor. The "studio" facet
is activated by a human who has a place to offer. Consequences:

- No "Studio-as-organisation" actor exists anywhere in the model.
- Studio-as-organization collapses into Studio-as-human-facet for MVP and beyond.
  (Multi-person operations — franchises, groups — are one Studio human with multiple spaces,
  or an association of Studio humans; subjectivity always rests with the individual human.
  This is out of MVP scope but the principle holds permanently.)
- Regardless of headcount, **the Studio human risks their own Довіра** for what happens in
  their space. Staff/helpers do not become trust-bearers.

### Delegation
A Studio human may grant another human access to manage the space. The delegate acts
under that trust; Довіра for the space stays attributed to the Studio human.

Old studio-internal role names land here:
- **Instructor → Practitioner.** Not a studio-internal role; a Practitioner facet.
- **StudioAdmin / Receptionist → delegated human helpers** with granted access. Not primary
  personas. Trust stays with the Studio human, not the delegate.

### Irreversibility
Once a person has begun a Practitioner or Studio facet, the record cannot be deleted —
it can be paused/suspended, not removed. (Consistent with the immutable ledger invariant.)

---

## HF-2 — Registration and onboarding

- **Single landing for everyone.** Identical entry regardless of intended facet.
- **Lightweight registration**, preferably phone-number based.
- **Post-registration wizard** captures:
  1. Interested у-сін elements (which practice clusters interest them).
  2. Preferred facet: Student / Practitioner / Studio.
  3. Optional additional questions (preferences, disciplines, etc.).
- **Booking requires verification.** A user may browse without verified contact; booking
  requires a validated contact.
- After the wizard the user lands on a dashboard for their chosen facet, but may add or
  switch facets at any time.

Authoring work: `docs/product/onboarding-spec.md` (TRC-ONBOARDING-001).

---

## HF-3 — Per-facet capabilities

### Student facet
- Dashboard: overview of Studios and Practitioners in the user's interested elements.
- Browse Studio/Practitioner detail; see slots and upcoming sessions.
- Self-booking (requires verified contact).
- Search by Studio or by Practitioner → list of available slots filtered by time and place.
- Expressed-demand (Feedback mechanism): signal interest in a slot that is full or does not
  yet exist ("if you open this, I'll attend"). Captured via the Feedback mechanism, addressable
  to Studio or Practitioner — not a separate core entity.
- Receive notifications from Practitioners about shared upcoming events.
- May activate Practitioner facet or Studio facet at any time.

### Practitioner facet
- Specifies disciplines and place expectations (capacity, noise, accessibility, etc.) — see
  place-characteristics-schema.md for the shared vocabulary.
- Dashboard: feed of suitable Studios + Students connected to them.
- Browse Studios and slots they could use.
- Content Hub / public blog (text, images). Subscribers receive notifications on updates.
- Intent (Намір) declarations — see HF-4 and intent-commitment-event-spec.md.
- If multiple elements chosen, filter by element and by discipline within.

### Studio facet
- Must describe the space: rules, conditions, capacity, noise, accessibility, and which
  disciplines they want to host. See place-characteristics-schema.md.
- If Practitioners are already present, form regular slots.
- Public landing page and Content Hub / blog (same Content Hub mechanism, per HF-6).
- Intent (Намір) declarations for the space — e.g. needs a Practitioner for a slot.
- Delegation: may grant access to human helpers for day-to-day operations.

---

## HF-4 — Intent → Commitment → Occurrence → Trust signal (act-type sequence)

This section names the act-type sequence and states what is settled. Full domain authoring
lives in `docs/domain/intent-commitment-event-spec.md` (TRC-INTENT-EVENT-001).

**Settled model (all open questions resolved — see resolution logs R2–R5):**

1. **Intent (Намір) match — light stage.** Practitioner or Studio declares Намір; others
   see it and express their own Намір. Matching Intents form a plan, not yet an obligation.
   Backing out here is light/neutral (especially if early).

2. **Commitment — full stage.** An explicit, conscious step: a Student books a practice;
   a Practitioner confirms they will run it; a Studio confirms the space. Commitment =
   accepted obligation. This is the full trust-bearing stage.
   - Commitment is recorded as an immutable **fact** (not a delta).
   - Cancellation requires a **reason**; the other party evaluates it. Cancellation is
     a human-evaluated request, never auto-adjudicated.
   - System records the cancellation+reason; surfaces it to the affected party.

3. **Occurrence** — who participated and whether the event happened is recorded as
   immutable **facts** from participant signals.

4. **Optional trust-signal act ("the scales")** — offered to each participant after the
   event (or non-event). One weighted question: "change trust — and which way?"
   (up / neutral / down). Optional: ignoring = no act = no trust change. Offered only
   to direct participants.
   - This is an **application of the existing trust-economy weight model** (additive base
     delta × context multiplier), not a new model. The participant's signal supplies the
     direction/judgment; weights are community-governed per DEC-027.
   - Host-less event: no Studio participant → no Studio trust signal. The rest of the
     sequence (Намір → Commitment → Occurrence → optional act) works identically.

**Constitutional fit:** acts only ✓ · shared act (participants only) ✓ · system has no
subjectivity (records facts, asks, warns; humans judge) ✓ · immutable ledger ✓ ·
non-negative ✓ (floored at zero per invariant #5).

---

## HF-5 — Place-characteristics schema

One shared vocabulary of place properties:
- The **Studio human declares** their space's properties when describing it.
- The **Practitioner expects/filters** on the same properties.
- The system matches expectation ↔ declaration.

This is a symmetric schema driving both the Studio's place-description form and the
Practitioner's expectation filter.

Authoring work: `docs/domain/place-characteristics-schema.md` (TRC-PLACE-SCHEMA-001).

---

## HF-6 — Content Hub (one mechanism)

The per-person blog (Practitioner blog, Studio blog) and the Content Hub are **one system**.
Practitioner and Studio content is the Content Hub applied at the person/facet level.
No second blog system is built.

---

## HF-7 — View filtering by practice type

- The у-сін element(s) and disciplines a user selects filter their feed and views.
- Applies across all facets (Student discovery feed, Practitioner studio feed, etc.).
- Within an element, can filter to a specific discipline.
- Drives off the discipline-taxonomy.md element/discipline taxonomy (TRC-MASTERY-MAP-001).

---

## HF-8 — Feedback

- A Feedback mechanism lets a Student leave feedback to a Studio or a Practitioner.
- Includes expressed-demand (see HF-3 Student facet).
- Feedback ≠ trust signal unless it is an explicit act per trust-economy invariants.

---

## Governance flags

The following constitutional/vision documents contain terms or framing that the human-first
model refines. **These documents are NOT edited here** — amendments go through governance
per product-constitution.md §II.7.

| Document | What needs amendment | Governance task |
|---|---|---|
| `vision.md` (TRC-VISION-001) | Uses "teacher / studio / client" as three-layer identity and "independent movement teachers" as primary. The human-first model extends this: all three are facets of one person, Studio = human. The vision's core commitments (portable brand, no lock-in, zero % cut) remain fully consistent — this is terminology alignment, not mission change. | Add a vision addendum expressing facet model in its own terms. |
| `trust-economy.md` (TRC-TRUST-ECONOMY-001) | Act taxonomy ("to be authored, Epic #452") needs Commitment, Cancellation, Occurrence, and Trust-signal act-types added. The weight model already supports them. Constitutional invariants are unchanged. | Author act-type entries into the taxonomy table in Epic #452 domain blueprint. |

---

## Pending authoring work

These are authoring tasks against settled decisions — not open design questions.

| Item | Document | Epic |
|---|---|---|
| Slot Commitment / Cancellation / Occurrence / Trust-signal act-types into act taxonomy | `docs/domain/intent-commitment-event-spec.md` | #452 |
| Full place-characteristics field list | `docs/domain/place-characteristics-schema.md` | #452 or new |
| Registration/onboarding wizard spec | `docs/product/onboarding-spec.md` | M5 |
| Facet switcher UI component (shell level) | UX archeytpes + Blazor component | M5 |
| Data model: `UserAccount` + facet records | see §Data model note | M5 |
| vision.md governance addendum | governance task | post-M5 |

---

## Data model note (schema implications, code not yet implemented)

The shift "three account types → three facets of one person" has schema implications.
Product not yet released — migration rebuild is acceptable.

Current state (approximate):
- `TeacherProfile` — platform-scoped, portable (already human-first in model)
- `Studio` / tenant — studio-as-org concept in tenancy layer
- `Client` / `User` — separate from teacher identity

Target state (to be designed in Epic #452 / data-model task):
- One `Person` aggregate (or `UserAccount` with facet records) per human identity
- `PractitionerFacet`, `StudioFacet`, `StudentFacet` as sub-entities/value objects on the person
- Studio loses org-actor status; becomes a facet record on a human + a place description
- `TeacherProfile` likely merges into or becomes `PractitionerFacet`
- Delegation: access grants on the Studio facet record

**No code changes in this commit.** This note feeds the data-model task in the backlog catalog.
