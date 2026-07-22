# Human-First Model — Requirements (from owner scenarios)

Trace ID: TRC-HUMAN-FIRST-REQ-001
Status: DRAFT requirements, captured from owner-described scenarios. Aligns the
product with the constitution (human-first) and supersedes the studio-centric
persona model. Open questions marked OPEN — to resolve before spec.
Related (ground truth this must stay consistent with):
- product-constitution.md (TRC-CONSTITUTION-001) — "value belongs to the people"
- mission.md (TRC-MISSION-001) — "everyone is simultaneously teacher and student;
  the platform does not fix roles — it records acts"
- vision.md (TRC-VISION-001) — portable brand; note: term shift below refines it
- trust-economy.md (TRC-TRUST-ECONOMY-001) — Довіра, public act invariants
- personas-and-workflow-journeys.md — SUPERSEDED by this human-first model
- mastery-map.md — у-син elements / disciplines (drives view filtering)

---

## Terminology decisions (settled with owner)

- The three categories are **one human with switchable facets**, not account types.
- Naming is **language only** — the underlying thing is a *person*:
  - **Шукач / Seeker** (was "student") — a seeker of knowledge. Latin *studium* =
    study/striving; "student" already means seeker. Keep this sense.
  - **Практик / Practitioner (Ведучий / Leader in act)** — a person whose knowledge
    is applicable in practice and valuable to transmit.
  - **Хост / Host** (was "studio") — *studio* = It. workshop / L. *studium*
    (diligence, workspace). A host is a **person who provides a space**, not an
    organisation. **Studio-as-organisation collapses into Host-as-human-facet.**
- One-word essence: Seeker = **Шукач/Seeker**; Practitioner = **Ведучий/Leader**;
  Host = **Хост/Host**.
- Consequence: old studio-internal roles (StudioAdmin, Receptionist, Instructor)
  are NOT primary personas. They become **delegated functions inside the Host
  facet** (OPEN: how delegation is modelled — see OPEN-1).

---

## R1 — Registration & onboarding

- R1.1 Single landing for everyone; identical entry regardless of intended facet.
- R1.2 Mandatory registration, **lightweight, preferably phone-number based**.
- R1.3 A **wizard** after registration captures:
  - R1.3.1 Interested **у-син elements (stихії)** — which practices interest them.
  - R1.3.2 Preferred **facet**: Seeker / Practitioner / Host.
  - R1.3.3 Optional **additional questions** to form preferences.
- R1.4 **Booking requires verification** — a user may browse, but to book, contact
  data must be validated (verified contact).
- R1.5 After the wizard, the user lands on a **dashboard appropriate to their
  chosen facet** (see R4), but may add/switch facets at any time (R3).

## R2 — Identity, brand, facets

- R2.1 **One account = one person**, who may simultaneously be Seeker, Practitioner,
  and Host. Facet = a state of the person, never a separate account.
- R2.2 Identity, brand, and Довіра belong to the **person**, visible across facets
  (constitution: portable, person-owned).
- R2.3 **Practitioner and Host each have their own: public landing page, settings
  (including payment systems, Telegram, and other personal promotion/service
  integrations).** Per-person, per-facet brand surface.
- R2.4 **Irreversibility:** once a user has begun a Practitioner or Host facet, the
  record of it **cannot be deleted** — it can be **paused/suspended**, not removed.
  (Consistent with constitution: acts are part of the immutable record.)

## R3 — Facet switching & filtering

- R3.1 A **toggle / radio-style switcher** moves the user between facets
  (Seeker / Practitioner / Host).
- R3.2 A **filter by у-син element and by discipline within an element** is
  available alongside the switcher.
- R3.3 **Same component interface across facets** — page design is identical
  between facets; only the **content/data differs**, never the layout/structure.

## R4 — Per-facet capability

### R4.1 Seeker (Шукач) — "the more you describe what you seek, the easier the search"
- R4.1.1 Dashboard = overview of **studios (hosts) and practitioners** in the
  user's interested element(s).
- R4.1.2 Read host/practitioner detail; see **slots and upcoming sessions**.
- R4.1.3 **Self-booking** (requires verification, R1.4).
- R4.1.4 Search **by host** or **by practitioner** → list of available slots,
  filtered to suitable time and place.
- R4.1.5 **Expressed-demand (feedback form):** a seeker may tell a host or
  practitioner they'd attend a slot that is full or does not yet exist ("I like
  this studio but can't make it; if you open a slot at a convenient time, I'll
  come"). Captured as **part of the Feedback mechanism** (see R6), addressable to
  host or practitioner. [Owner: model this as feedback, not a new core entity.]
- R4.1.6 Seekers **receive notifications from practitioners** about shared upcoming
  events (e.g. "bring good spirits").
- R4.1.7 May **open a Practitioner facet or become a Host at any time.**

### R4.2 Practitioner (Практик / Ведучий) — focus: visibility, leadership, presenting skill
- R4.2.1 Specifies **disciplines** and supporting info (OPEN: requirements toward a
  host — see OPEN-2).
- R4.2.2 Dashboard = **feed of suitable studios (hosts)** + **seekers connected to
  them**. The **Seeker–Practitioner–Host link is mandatory**, with variations.
- R4.2.3 Browse studios and slots they could use.
- R4.2.4 **In-system blog** (text / images). Seekers and studios/hosts subscribed
  to a practitioner **receive notifications of blog changes**. (Reconcile with
  Content Hub — see OPEN-3, do not build a second blog system.)
- R4.2.5 **Intent (Намір) declarations** — see R5.
- R4.2.6 If several elements chosen, **filter by element and by discipline within.**

### R4.3 Host (Хост)
- R4.3.1 **Must describe** the host space: rules, conditions, capacity (number of
  people), and **which disciplines they want to host** as practices.
- R4.3.2 If practitioners are already present, **form regular slots.**
- R4.3.3 Has own **public landing page and blog** (like practitioner).
- R4.3.4 **Intent (Намір) declarations** specific to host — see R5 (e.g. needs a
  practitioner for a slot / a substitute → publishes a slot visible to
  practitioners).

## R5 — Intent (Намір) and the Public Act (Довіра-bearing)

The owner's "initiative" = **Намір (Intent)** in product terms. This is the
mechanism that produces Довіра-bearing public acts. Must be precisely defined
because it drives trust metrics (constitution: Довіра changes only from a verifiable,
attributable public act in which the signalling actors participated).

- R5.1 A **Practitioner declares an Intent**: to run a practice at a time, in a
  place / type of place, needing a host of roughly X kind and ~N people.
- R5.2 A **Host declares an Intent**: e.g. needs a practitioner for a slot or a
  substitute → the slot becomes **visible to practitioners**.
- R5.3 **Seekers and Hosts see a practitioner's Intent; Practitioners see a host's
  Intent** and may **express their own Intent** to host / participate.
- R5.4 **Matching Intents** (seeker(s) + host + practitioner align, per the
  required link with variations) → leads to a **Public Act** (the event happens).
- R5.5 Events may also run **without a host** under similar conditions (OPEN-4:
  define the without-host variant precisely).
- R5.6 **Breaking a declared Intent** (a party who aligned then violates it) leads
  to a **potential trust (Довіра) change** — a negative-capable act. Applies to
  practitioner, host, and seeker symmetrically.
- R5.7 **Event definition must be precise enough to yield Довіра metrics** — what
  counts as the event occurring, who participated, what completion/violation means.
  This is the act schema underlying R5.4/R5.6. [Owner: explicit requirement.]
- R5.8 Intent → match → act → Довіра must satisfy constitutional invariants:
  acts only, shared-act required (signaller participated), actors-only (no system
  subjectivity), immutable ledger, privacy by default.

## R6 — Feedback

- R6.1 A **Feedback mechanism** lets a Seeker leave feedback to **either a Host or a
  Practitioner.**
- R6.2 Includes the **expressed-demand** case (R4.1.5): "open a suitable slot and
  I'll attend."
- R6.3 (Reconcile with any existing review/feedback concept; relation to Довіра is
  via acts, not raw feedback — feedback ≠ trust signal unless it is an act.)

## R7 — View filtering by practice type ("type determines views")

- R7.1 The у-син element(s) and disciplines a user selects **filter their feed/views.**
- R7.2 Example: a Seeker practising "earth" + "water" sees views narrowed to those;
  within "earth", can filter to a specific discipline.
- R7.3 Applies across facets (Practitioner/Host feeds filter the same way).
- R7.4 Drives off the mastery-map element/discipline taxonomy (mastery-map.md).

## R8 — Unified component UI (cross-cutting)

- R8.1 One landing, one registration, one component system.
- R8.2 Page archetypes identical across facets; **facet/role changes content, not
  layout** (ties to ux-foundation atomic archetypes).
- R8.3 Facet switcher + у-син/discipline filter live at the shell level.

---

## OPEN questions (resolve before spec)

- **OPEN-1 (Host delegation):** Host is a human facet, but a real venue may have
  staff (reception/admin). How is delegation modelled — sub-actors under a Host?
  invited helpers? Out of MVP? (Old StudioAdmin/Receptionist land here.)
- **OPEN-2 (Practitioner→Host requirements):** what a practitioner specifies as
  requirements toward a host (R4.2.1) — define the fields.
- **OPEN-3 (Blog vs Content Hub):** reconcile the per-person blog (R4.2.4/R4.3.3)
  with the existing Content Hub — one system, not two.
- **OPEN-4 (Event without host):** precise definition of the host-less event
  variant (R5.5) and its act/Довіра treatment.
- **OPEN-5 (Event/act schema):** the full Намір→match→event→act definition (R5.7) —
  this is a domain + constitution-touching piece; likely its own domain spec, since
  it affects trust-economy invariants. Decide: detail here or separate domain spec.
- **OPEN-6 (vision.md term shift):** vision.md says teacher/studio/client, primary
  = teacher. This model says Seeker/Practitioner/Host as facets of one person.
  Needs a vision addendum via governance — not a silent edit.
- **OPEN-7 (Studio-as-org fully gone?):** confirmed studio collapses into Host
  facet for the human-first model — but does any multi-person studio *organisation*
  remain (franchises, groups in vision's white-label tier)? Or strictly person-hosts
  for MVP?

## Next step
Owner reviews/corrects this requirement list → resolve OPENs (especially OPEN-5,
the event/act schema, and OPEN-1, host delegation) → then write the spec + the
Claude Code prompt (human-first realignment: personas addendum, archetypes,
registration/onboarding, facet model, intent/event domain, backlog epic).
