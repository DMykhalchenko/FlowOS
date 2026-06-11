# Human-First Model — Backlog Catalog

Trace ID: TRC-HUMAN-FIRST-CATALOG-001
Status: Active. This catalog is the output of the human-first model realignment; use it
to create GitHub issues and Epic structure. Issues are NOT created here — only listed.
Related:
- human-first-model-spec.md (TRC-HUMAN-FIRST-SPEC-001) — source
- intent-commitment-event-spec.md (TRC-INTENT-EVENT-001)
- place-characteristics-schema.md (TRC-PLACE-SCHEMA-001)
- onboarding-spec.md (TRC-ONBOARDING-001)

---

## Priority framing

Human-first is a **structural shift** — it affects identity, personas, domain model,
and data schema. It takes priority over UI polish defects (which are addressed separately
in the fitness analysis backlog). The rough order: identity/facets → data model →
registration/onboarding → domain act-types → UI surfaces.

---

## Domain: identity / facets

| # | Type | Title | Notes | Milestone |
|---|---|---|---|---|
| HF-ID-1 | Epic | Human-first persona model realignment | Parent for all facet/identity work. Contains HF-ID-2 through HF-ID-5 and data-model tasks. | M5 |
| HF-ID-2 | Task | Define `PersonFacet` model — `PractitionerFacet`, `StudioFacet`, `StudentFacet` on one person | Data model design. Supercedes separate account-type model. | M5 |
| HF-ID-3 | Task | Facet switcher UI component (shell level) | Top-nav or sidebar toggle. Switches active facet; same layout across facets, different content. | M5 |
| HF-ID-4 | Task | Facet irreversibility — pause/suspend, not delete | On Practitioner and Studio facet records: support `Paused` state; block `Delete`. | M5 |
| HF-ID-5 | Task | Studio facet: human-owner model, delegation grant mechanism | Studio no longer an org-actor; Studio human grants access to helpers. Replaces StudioAdmin/Receptionist as org-internal roles. | M5 |

---

## Domain: registration / onboarding

| # | Type | Title | Notes | Milestone |
|---|---|---|---|---|
| HF-OB-1 | Task | Single landing — facet-neutral entry point | `/` or `/join`; no role-split before registration. | M5 |
| HF-OB-2 | Task | Phone-number based registration (OTP / magic-link) | Lightweight auth. Fallback: email+password if phone auth deferred. | M5 |
| HF-OB-3 | Task | Post-registration wizard: у-сін element picker → facet → optional questions | 3-step wizard. Multi-select elements; facet choice; optional facet-specific fields. | M5 |
| HF-OB-4 | Task | Verification gate: verified contact required for booking | Browse OK without; book only with verified contact. | M5 |
| HF-OB-5 | Task | Facet activation flow: add a new facet after onboarding | "Activate Practitioner facet" / "Activate Studio facet" from profile. Records immutable fact. | M5 |

---

## Domain: intent / commitment / event (Epic #452 act-types)

| # | Type | Title | Notes | Milestone |
|---|---|---|---|---|
| HF-IE-1 | Task | Author Commitment/Cancellation/Occurrence/TrustSignal act-types into taxonomy | Add to trust-economy.md act taxonomy table. Delta weights community-governed. See intent-commitment-event-spec.md. | #452 |
| HF-IE-2 | Task | `CommitmentMade` / `CommitmentCancelledWithReason` domain events | Immutable ledger facts; no trust delta; surface cancellation+reason to other party. | #452 |
| HF-IE-3 | Task | Occurrence recording: session happened / no-show | Participant-confirmation mechanism (leader marks or mutual). Fact only, no delta. | #452 |
| HF-IE-4 | Task | Trust-signal act ("the scales") — optional post-event participant act | Single up/neutral/down question; optional; participants only; feeds existing weight model. | #452 |
| HF-IE-5 | Task | Host-less event variant | Same flow without Studio participant; no Studio commitment/occurrence/trust-signal. | #452 |
| HF-IE-6 | Task | Intent (Намір) declaration UI: directional Intent for Practitioner and Studio | Practitioner Intent: session + time + place-type + ~N participants. Studio Intent: slot + discipline needed. | M5 |

---

## Domain: place schema

| # | Type | Title | Notes | Milestone |
|---|---|---|---|---|
| HF-PL-1 | Task | Author full place-characteristics field list | Extends the core fields in place-characteristics-schema.md with equipment, availability, pricing, outdoor variant. | #452 or M5 |
| HF-PL-2 | Task | Studio place-description form | Studio fills in place properties at setup/edit. Tied to place-characteristics-schema.md. | M5 |
| HF-PL-3 | Task | Practitioner place-expectation filter | Practitioner specifies expectations; system filters Studios. | M5 |
| HF-PL-4 | Task | Place-matching feed logic | Read model: match Practitioner expectations ↔ Studio declarations. | M5 |

---

## Domain: content hub

| # | Type | Title | Notes | Milestone |
|---|---|---|---|---|
| HF-CH-1 | Task | Per-person Content Hub surfaces: Practitioner blog + Studio blog | Content Hub applied at person/facet level. One mechanism, two facet surfaces. See existing Content Hub bounded context. | M5 |

---

## Domain: view filtering

| # | Type | Title | Notes | Milestone |
|---|---|---|---|---|
| HF-VF-1 | Task | Author discipline → element cluster mapping table | Data table needed for element picker and view filtering. Source: mastery-map.md taxonomy. | M5 |
| HF-VF-2 | Task | Shell-level element + discipline filter | Filter persisted per user session; drives all three facet feeds. | M5 |
| HF-VF-3 | Task | Student discovery feed filtered by element/discipline | Practitioners and Studios in selected elements shown first. | M5 |
| HF-VF-4 | Task | Practitioner studio-browsing feed filtered by element/discipline | Studios that welcome the Practitioner's disciplines. | M5 |

---

## Data model / migrations

| # | Type | Title | Notes |
|---|---|---|---|
| HF-DM-1 | Task | Design `Person` + facet record data model | One `Person` (or extended `UserAccount`) with `PractitionerFacet`, `StudioFacet`, `StudentFacet` sub-records. Replace separate org-actor Studio model. See human-first-model-spec.md §Data model note. |
| HF-DM-2 | Task | Evaluate merge/replacement of `TeacherProfile` → `PractitionerFacet` | `TeacherProfile` is already human-first; this task assesses whether it becomes the facet record or is superseded. |
| HF-DM-3 | Task | Rebuild migrations for facet model | Product not yet released. Acceptable to rebuild migrations from scratch for the new schema. Depends on HF-DM-1. |
| HF-DM-4 | Task | Delegation access-grant table on Studio facet record | Who has delegate access to a Studio facet. Replaces studio-org role assignment. |

---

## Governance tasks (constitutional documents — amendments go through governance)

These are NOT implementation tasks. They record where constitutional documents need
formal amendments per product-constitution.md §II.7.

| Document | What needs amendment | Status |
|---|---|---|
| `vision.md` (TRC-VISION-001) | "teacher / studio / client" three-layer model → Practitioner/Studio/Student as facets of one person. Core commitments unchanged; this is terminology and framing alignment. | Governance: vision addendum required before or alongside M5 persona work. |
| `trust-economy.md` (TRC-TRUST-ECONOMY-001) | Act taxonomy (§Act examples) needs Commitment/Cancellation/Occurrence/TrustSignal act-types added. Weight model unchanged. Constitutional invariants unchanged. | Author as part of Epic #452 domain blueprint. Then propose as amendment to the trust-economy §Act examples table. |

---

## What is explicitly NOT in this catalog

- UI polish defects (raw GUIDs, ISO dates, DataGrid overflow, native selects) — tracked
  separately in docs/ui/analysis/ui-fitness-analysis.md and issues #935–#946.
- Auth-pages styling (#940) — separate UI track.
- Flow-line implementation — deferred.
- Admin Settings gap pages (Branding/Localization/Team/Audit) — separate track.
- LearningPaths feature — separate module, already in progress.
