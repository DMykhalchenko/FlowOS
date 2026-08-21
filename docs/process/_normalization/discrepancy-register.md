# Discrepancy Register (Documentation Normalization)

Trace ID: TRC-DOCS-NORM-REGISTER-001
Status: Recreated 2026-08-19 (S2 session). Append-only per
`documentation-review-normalization-plan.md` principle 2 — new sessions append
findings, never rewrite closed ones.
Related: `docs/process/documentation-review-normalization-plan.md` (TRC-DOCS-NORM-001).

## Note on continuity

This file previously existed for the S1 session (2026-06-14) and recorded
DISC-001..007. It was removed as a session working file some time before
2026-08-19 (its findings are only recoverable from PR history: #1150, tasks
#1151–#1156 — the T6 execution epic). This recreation starts numbering at
DISC-008 rather than re-deriving the S1 numbers from PR history, since the S1
findings are already closed/executed and re-listing them here would not change
their status. **DISC-001 is the one exception** — it is still open (see
DISC-008 below, which reconfirms it) and is referenced by name in
`docs/process/governance-proposal-щаблі-removal.md`, so that name is kept alive
rather than renumbered.

Columns: ID · File(s) · Type · Rule violated · Finding · Route · Status.

---

## S1 (2026-06-14) — historical, not reproduced here

See PR #1150 (epic) and #1151–#1156 (tasks) for DISC-001..007's original text.

### DISC-001 — Щаблі constitutional stranding

**Closed 2026-08-19.** Not re-derived here — see **DISC-008** below (S2), which is this
same finding reconfirmed live, then resolved. This stub exists so "DISC-001"
resolves to something in this file instead of dead-ending in prose; the full
finding text lives at DISC-008.

---

## S2 (2026-08-19) — Trust corpus

Scope: `trust-mechanism-spec.md`, `_archive/product/trust-mechanism-resolution-*`,
`constitutional-mechanism-gap-map.md`, `platform-hardening-roadmap.md`,
`trust-hardening-milestones.md`, `architecture/domain/trust-ledger-blueprint.md`,
`decision-log.md` (DEC-017/022/023/024/025/027/029/030).

### DISC-008 (= S1's DISC-001, reconfirmed) — Щаблі constitutional stranding (GOV-FLAG-C)

- **File(s):** `product-constitution.md` Article III-B.2, `constitution-governance.md`
  §Expansion policy, `trust-economy.md` §"Trust Milestones — Щаблі".
- **Type:** Dangling reference / stale mechanism in constitutional layer.
- **Rule violated:** governance principle 3 (docs project reality) — the constitution
  still gates community trust-weight governance and the community-ownership Expansion
  trigger on "Майстер щабель," a credential RES-007 (`trust-mechanism-spec.md`) removed
  from the mechanism entirely. `trust-economy.md` §Щаблі still describes the removed
  ladder as a live, designed mechanism (named stages, GDPR portability, W3C VC intent).
- **Finding:** **Still open — verified live at S2**, not resolved since S1. A complete
  DRAFT governance proposal already exists at
  `docs/process/governance-proposal-щаблі-removal.md` (T6-5, 2026-06-15) with owner-
  confirmed replacement language for all three files and Option A (archive, not
  relocate) selected for the trust-economy.md section. It is still `Status: DRAFT —
  requires quorum per Article V`. No constitutional file may be edited outside that
  quorum session (hard rule — see AGENTS.md → Development Rules, "Never mutate
  GitHub/constitutional docs without...").
- **Route:** **Governance** (owner + quorum session per Article V). Not executable by
  this or any Claude Code session.
- **Status: CLOSED 2026-08-19 (#4194).** Owner ruled: "Щаблі is a rudiment, remove it."
  A second, later design was found for the same two articles — `governance-transfer-
  trigger-blueprint.md` (issue #1307, epic #1082, Option C, a dual-gate skeleton/flesh
  readiness signal) — which disagreed with `governance-proposal-щаблі-removal.md`'s
  simpler "poll of participants" text; owner selected the blueprint's Option C. Applied
  via Article V quorum (single-owner phase, second review pass — see PR #4196):
  `product-constitution.md` III-B.2 re-keyed off the active Довіра-bearing participant
  base; `constitution-governance.md` Expansion trigger replaced with the dual-gate
  signal (**DEC-068**, decision-log.md); `trust-economy.md` §Щаблі archived to
  `_archive/product/trust-milestones-щаблі.md` (Option A, as T6-5 originally drafted).
  GDPR-portability (DEC-026), orphaned by the removal, deferred to a separate tracked
  task, #4195 — not silently dropped. See PR #4196 for the full change and DEC-068's
  annotation for the two-proposal conflict record.

### DISC-009 — §Act terminology (GOV-FLAG-A) — RESOLVED, no action needed

- **File(s):** `trust-mechanism-spec.md` §"Act = convergence of three contributions".
- **Type:** Terminology drift (was: contribution table said "Payment / resource",
  sequence diagram said "client presence" — internal disagreement).
- **Finding:** **Resolved.** The current contribution table (line ~143–147) already
  reads "Presence | Student(s) | attendance — physical participation in the act" —
  no "Payment / resource" phrasing remains anywhere in the file. This matches the
  owner's stated resolution (GOV-FLAG-A: student's contribution = presence; payment
  is a form of presence, not what constitutes the act).
- **Route:** N/A — already executed, presumably during T6 (PR #1150 series), though
  not explicitly logged against this flag name.
- **Status:** Closed.

### DISC-010 — §Act boundary (GOV-FLAG-B, payment ⊥ trust) — RESOLVED, no action needed

- **File(s):** `trust-mechanism-spec.md` §"Weights: additive × multiplier".
- **Finding:** **Resolved.** Fee is modeled purely as an objective, verifiable act
  attribute feeding the multiplier `M` ("Fee present → M = 1.0 (no amplification)"),
  never as a trust-constituting quantity itself, and "the system records facts; it
  does not judge" is stated as a core-loop principle. This matches the owner's
  resolution: payment is one attribute participants may weigh, not what moves trust.
- **Route:** N/A — already executed.
- **Status:** Closed.

### DISC-011 (NEW) — Stale "payment/Student" phrasing outside trust-mechanism-spec.md

- **File(s):** `constitutional-mechanism-gap-map.md` (GAP-1, was line 74),
  `platform-hardening-roadmap.md` ("What is SETTLED" § Trust mechanism, was line 19).
- **Type:** Downstream summary drift — two files still described the third act
  contribution as "payment (Student)" / "payment/Student" after the canonical spec
  (`trust-mechanism-spec.md`, corrected per DISC-009/GOV-FLAG-A) moved to
  presence-language. Violates "one source of truth per category" — a summary
  disagreeing with the category's own current-truth carrier.
- **Route:** Claude Code — SafeToApply (wording-only correction to match the
  already-resolved canonical spec; no new decision, no constitutional file).
- **Status:** **Executed this session.** Both files reworded to "presence (Student —
  physical participation, not payment)" with a pointer to `trust-mechanism-spec.md`
  §Act.

### DISC-012 (NEW) — Stale DEC-number citation in gap-map header

- **File(s):** `constitutional-mechanism-gap-map.md` header ("Sourced from" list).
- **Type:** Stale index reference — cited `decision-log.md ... DEC-001..028`;
  `decision-log.md` currently runs through **DEC-082**, so the citation undercounts
  by more than 50 entries and will keep drifting every time it's hand-updated.
- **Route:** Claude Code — SafeToApply (reworded to not embed a specific max number,
  so it can't go stale the same way again — matches the normalization plan's own
  observation that a number here decays fast; see AGENTS.md's outbox-consumer-census
  precedent for "don't trust a count written in prose, point at the source instead").
- **Status:** Executed this session.

### Files read and found consistent (no findings)

- `_archive/product/trust-mechanism-resolution-*` (9 files) — all already carry
  CONSOLIDATED/superseded markers per `_archive/product/README.md`; none contradict
  current-truth `trust-mechanism-spec.md`.
- `trust-hardening-milestones.md` — already correctly describes the Щаблі trigger as
  void and routes it to governance (consistent with DISC-008); no "payment/Student"
  drift found.
- `architecture/domain/trust-ledger-blueprint.md` — already correctly documents Щаблі
  removal (D1) as a required pre-implementation step; consistent with RES-007.
- `decision-log.md` DEC-017/022/023/024/025/027/029/030 — present, and consistent
  with how `trust-mechanism-spec.md` cites them (core loop, opaque IDs, invariant-3
  discipline, weights, deception multiplier, neutral-1.0 decision, and the DEC-030
  entry this plan's own header already cites as "weightVersion per-entry").

---

## S3 (2026-08-19) — Human-first / facet / spaces / authorization

Scope: `human-first-model-spec.md`, `personas-human-first.md`,
`narrative-foundation-the-why.md`, `role-as-activated-facet-ux-entry.md`,
`role-spaces-ux.md`, `ui/blueprints/settings-ux.md`,
`architecture/authorization-model.md`, `market-thesis.md`.

### DISC-013 (NEW) — Stale "open questions" in two already-shipped facet docs

- **File(s):** `role-as-activated-facet-ux-entry.md`, `role-spaces-ux.md`.
- **Type:** Stale open-questions section in docs explicitly headed "Resolved and
  shipped... do not treat as an open question."
- **Finding:** Both docs still carried an "Open (carry to next session)" section
  listing 4 questions, all answered elsewhere and shipped: facet activation flow
  (self-serve/act-triggered, `authorization-model.md`), student feed scope
  (platform-wide, `ui/pages/me/feed/spec.md`'s Favorites follow-lens), settings-ux
  role-table reconciliation (done — `settings-ux.md` already uses facet language),
  and authorization-model impact (resolved — legacy tenant roles dissolved,
  two-dimension model). `role-as-activated-facet-ux-entry.md` also still asserted
  settings-ux.md "carries OLD role model — to reconcile," which was false.
  Independently corroborated: epic #1175 (Facet Identity & Authorization Model) is
  CLOSED.
- **Route:** Claude Code — SafeToApply (every pointer cites an already-shipped
  doc/feature; no new decision invented).
- **Status:** Executed (#4197, PR #4198).

### Files read and found consistent (no findings)

- `human-first-model-spec.md` — already says "all open questions resolved."
- `personas-human-first.md`, `narrative-foundation-the-why.md`, `market-thesis.md` —
  no staleness markers found.

## S4 (2026-08-19) — Payment / place / onboarding

Scope: `patterns/payment-patterns.md`, `domain/place-characteristics-schema.md`,
`product/onboarding-spec.md`, `ui/blueprints/onboarding-first-run-blueprint.md`,
`domain/intent-commitment-event-spec.md`.

### DISC-014 (NEW) — Stale superseded-IA citations in two onboarding docs

- **File(s):** `product/onboarding-spec.md`, `ui/blueprints/onboarding-first-run-blueprint.md`.
- **Type:** Both cited `information-architecture.md` (TRC-UX-IA-001), superseded since
  2026-07-08 (#1851); current-truth is `information-architecture-and-navigation.md`
  (TRC-IA-NAV-001).
- **Route:** Claude Code — SafeToApply.
- **Status:** Executed (#4212).

### DISC-015 (NEW) — Dead `/platform/onboarding` route claim

- **File(s):** `ui/blueprints/onboarding-first-run-blueprint.md`.
- **Type:** Route claim with no corresponding `@page` anywhere in `src/Web` (verified
  2026-08-19 by grep). The rest of this blueprint's Phase 1/2/3 content already carries
  a `⚠ SUPERSEDED` banner from its #2854 reconciliation; this specific claim (in the
  "Domain grounding" section, before the banner) had been missed by that pass.
- **Route:** Claude Code — SafeToApply (matches the doc's own established convention).
- **Status:** Executed (#4212).

### DISC-016 (NEW) — Suspected onboarding-spec.md / onboarding-first-run-blueprint.md duplication — NOT a duplicate

- **Finding:** The plan's original S4 scope flagged these as a possible dupe.
  Inspected: `onboarding-spec.md` covers general registration + facet choice (any
  actor); the blueprint covers studio/host tenant setup specifically. Different
  scope, no content overlap, already cross-referenced correctly. No action needed.
- **Status:** Closed — false positive, ruled out.

### DISC-017 (NEW) — Stale "Epic #452" routing pointers for still-genuinely-open authoring work

- **File(s):** `domain/place-characteristics-schema.md`, `domain/intent-commitment-event-spec.md`.
- **Type:** Both route their pending-authoring-work status through Epic #452, CLOSED
  2026-06-05. Verified against code (2026-08-19) that the underlying substance is
  still true: `PlaceCharacteristicsDto` has only `DisciplinesWelcomed`; no act-type
  enum exists anywhere in `src/Modules`. So "pending" is accurate — only the routing
  vehicle is stale.
- **Route:** Claude Code — SafeToApply (pointer-only fix, substance unchanged).
- **Status:** Executed (#4212).

### DISC-021 — `trust-economy.md` also cites the closed Epic #452 (lines ~114, ~459) — IN REVIEW (owner pass pending)

(Numbered DISC-021, not DISC-018 — 018 is already taken by the original S1-era IA-collision
finding, still cited live in this plan's S5 section. Caught before merge: `grep -rhoE
'DISC-[0-9]+' docs` before allocating a number, not just the highest number in this
recreated file, since this file's own numbering restarted at 008 without knowing the old
register's full range — the same class of mistake DEC-067/068 already taught this repo.)

- **File(s):** `product/trust-economy.md`.
- **Type:** Same stale-epic-pointer class as DISC-017, but `trust-economy.md` is a
  CODEOWNERS quorum-gated constitutional file (`.github/CODEOWNERS` "Trust economy
  mechanics" section) — per normalization principle 5, edits there need the same
  quorum-aware care as the DEC-068 change (#4194/#4196), not a bundled citation-freshness
  pass. `intent-commitment-event-spec.md`'s own Epic-#452 line 22 quoted
  `trust-economy.md` verbatim ("to be authored as part of Epic #452") — left untouched
  at S4 so the quote stayed accurate to its source until `trust-economy.md` itself was fixed.
- **Route:** Governance-adjacent (Claude Code could execute the citation fix, but
  bundling it into a routine S4 pass would under-signal that it touches a
  CODEOWNERS-gated file — flagging for a deliberate, separately-reviewed pass instead).
- **Status:** In review (#4222) — **requires the owner's explicit second review pass before
  merge**, per pattern #4194/#4196; this file is CODEOWNERS quorum-gated and that pass has not
  yet happened. Line ~114 ("to be authored as part of Epic #452") replaced with a
  pending-authoring statement that names Epic #452 as CLOSED and points to a live tracking
  issue instead of a closed epic; the `TRC-PRACTITIONER-FIRST-001` Trace-ID annotation
  replaced with a direct path to `architecture/domain/practitioner-first-blueprint.md` (the
  settled document itself, matching the sibling Trace-ID lines' own doc-path convention, so it
  cannot go stale the way an epic number can). `intent-commitment-event-spec.md`'s verbatim
  quote updated in lockstep so it still matches its source. **Peer review (Zenbook, on the PR)
  caught a second instance of the same defect one row above the fix**: the
  `TRC-REPUTATION-001` Trace-ID annotation cited Epic #451, also CLOSED
  (2026-06-05T09:51:07Z, an hour after #452) — same list, same defect, left unapplied. Fixed
  with the identical pending-authoring pattern as the #452 line, naming #451 as CLOSED rather
  than a routing vehicle. This status line itself was corrected in the same pass: an earlier
  draft stated the owner's second review pass as already completed, which was false at the
  time it was written — a reminder that this record is read as evidence a constitutional file
  was changed with the required care, and an unearned "done" here defeats that purpose as
  surely as an unearned one anywhere else in this file.

### Files read and found consistent (no findings)

- `patterns/payment-patterns.md` — already correctly separates the money contour from
  the trust contour ("payment presence/absence is never a source of a trust delta");
  no GOV-FLAG-B-class drift found.

## S5 (2026-08-19) — Suspected duplicates / stale

Scope and hypotheses per the plan: `mastery-map.md`, `information-architecture.md`
×2 + `ux-ia.md` (already resolved #1851 — re-verify only), `domain/` vs `domains/`,
discovery ×3 (`product/search-discovery.md`, `ui/blueprints/public-storefront-discovery-ux.md`,
`architecture/seo-geo-local-discovery-guide.md` + `operations/seo-geo-discovery-guide.md`),
`quality-evaluation-model.md`.

### DISC-019 (NEW) — trace-map.md: mastery-map.md at the wrong path, Trace ID collision

- **File(s):** `docs/trace-map.md`.
- **Type:** Two defects in one row. (1) The row cited `product/mastery-map.md`, but
  the file was moved to `_archive/product/mastery-map.md` during T6-2 — that path
  doesn't exist. (2) The row claimed `TRC-MASTERY-MAP-001`, the same Trace ID
  `product/discipline-taxonomy.md` legitimately carries (the rename target, per its
  own header) — two live-section rows for one Trace ID, exactly what "one source of
  truth per category" forbids. trace-map.md's own stated convention places
  superseded/archived docs in the **Archive Index** section, not the live path
  table with a wrong path.
- **Route:** Claude Code — SafeToApply.
- **Status:** **Executed this session.** Row moved from the Product section to the
  `_archive/product/` table in the Archive Index, with the correct filename and a
  reason citing RES-007 and the shared Trace ID.

### DISC-020 — All other S5 hypotheses verified and closed (no drift found)

- **`mastery-map.md`** — confirmed dead (Щаблі removed, RES-007); no live duplicate
  exists, only the archived copy. The archival itself is correct; only trace-map.md's
  pointer to it was wrong (DISC-019). Closed.
- **`information-architecture.md` ×2 + `ux-ia.md`** — already resolved per #1851, as
  the plan's own S5 entry already notes (strikethrough). Re-verified: both non-canonical
  files still carry their `⚠️ SUPERSEDED` banners pointing at
  `information-architecture-and-navigation.md` (TRC-IA-NAV-001). Closed, unchanged.
- **`domain/` vs `domains/`** — `docs/domains/` does not exist (verified via `find`);
  only `docs/domain/` does. Non-issue — there was never a second directory to
  reconcile. Closed.
- **Discovery ×3 / SEO ×2** — inspected all four files' headers, Trace IDs, and
  section structure. No Trace ID collision (TRC-SEO-001, TRC-DISCOVERY-SEO-001,
  TRC-PRODUCT-SEARCH-001, TRC-PUBLIC-BOOKING-001 — all distinct). Legitimate layer
  separation: `architecture/seo-geo-local-discovery-guide.md` = implementation
  (schema builder, NAP data model, tenant isolation); `operations/seo-geo-discovery-guide.md`
  = strategy/measurement guide (SEO vs GEO-AI vs Local, priorities); `product/search-discovery.md`
  = short mandatory-requirements baseline; `ui/blueprints/public-storefront-discovery-ux.md`
  = UX composition. The two SEO docs already cross-reference each other in their
  Related lines. Confirmed false alarm. Closed, unchanged.
- **`quality-evaluation-model.md`** — read in full: defines CI/audit quality gates
  (`flowos audit`/`flowos drift` tooling — Passed/Warning/Failed/etc. state machine),
  not a system that evaluates participants. Does not touch invariant 3. Confirmed
  false alarm, matching the plan's own hedge ("вероятно ложная тревога"). Closed,
  unchanged.

### DISC-022 (NEW) — One residual "StudioOwner" reference in settings-ux.md

- **File(s):** `ui/blueprints/settings-ux.md`.
- **Type:** Found by peer review (Zenbook, on PR #4198/S3), not by this session's own
  DIFF pass — recorded here per S3/S4's own claim that settings-ux.md fully uses facet
  language: one residual hit survived, "Wire billing/subscription settings to the
  billing capability (feature #343), StudioOwner-only" (Follow-Up Implementation Tasks).
  Contradicted the same doc's own settings table, which already says "Host facet
  (studio operator)... the sole operator of platform billing/subscription."
- **Route:** Claude Code — SafeToApply (one-word terminology fix, matches the doc's own
  already-updated table).
- **Status:** Executed this session (folded into S5 per review guidance — pushing to
  #4198 directly would have dropped its approval for a one-word fix).

### Files read and found consistent (no findings)

See DISC-020 above — this session's findings are almost entirely closures of
speculative hypotheses from the plan's original S5 scope, not new drift.

## S6 (2026-08-19) — Периферия по индексу

Scope: остаточные находки реестра (проверены — единственная открытая, DISC-021,
корректно оставлена governance-adjacent, не трогалась) + T4 skill-кандидаты.

### DISC-023 (NEW) — trace-map.md Skills table violated its own stated invariant

- **File(s):** `docs/trace-map.md` §Skills.
- **Type:** The table's own header says "every `.claude/skills/*/SKILL.md` on disk
  has exactly one row above — the set registered here equals the set on disk." It
  did not: listed `flowos-deploy/SKILL.md` (moved to `flowos-ops` per flowos-ops#909,
  per `AGENTS.md`/`CLAUDE.md`'s own note — the deploy runbook lives there now), and
  was missing a row for `verify/SKILL.md` (exists on disk, load-bearing — dev-server
  startup, screenshot/claim-verification harness, UI DoD gate).
- **Route:** Claude Code — SafeToApply (matches the table's own stated rule; verified
  against the actual `.claude/skills/` directory listing before fixing).
- **Status:** Executed this session (#4216).

### Files read and found consistent (no findings)

- T4 skill-candidates note (`trust-economy-interpreter`, `context-index-builder`) —
  re-verified against the current `.claude/skills/` listing: both still genuinely
  unbuilt, note remains accurate. No change needed.
- DISC-021 (trust-economy.md's own closed-Epic-#452 citations, flagged governance-
  adjacent at S4) — re-confirmed still open, still correctly routed. Not executed
  here; still needs its own deliberate, separately-reviewed pass.

## S7 (2026-08-19) — Post-growth sweep (mechanical, not exhaustive)

Scope decided at session start: the corpus grew to 450 `.md` files vs ~120 at the
plan's original snapshot, 278 added since 2026-06-14 — far too many to read
individually in one session (the plan's own S7 note already said so). Ran a
**bounded, mechanical** pass instead: corpus-wide grep for the staleness markers
that caught real drift in S1–S6, and a corpus-wide Trace ID collision check (the
same mechanical check that caught the real mastery-map/discipline-taxonomy
collision at S5). **This is not a per-file semantic review** — that remains
separate, much larger future work, explicitly not attempted or claimed done here.

### DISC-024 — Staleness-marker sweep: 3 candidates outside S1–S6 scope, zero fixable

- **Method:** `grep -rlE "to reconcile|carries OLD|carry to next session" docs`
  (tight set — the phrasing that actually found real drift in S3), scoped to files
  not already covered by S1–S6.
- **Findings, all verified by reading, none fixed:**
  - `docs/operations/deploy-env-reference.md` §"Known drift to reconcile" — checked
    against the actual code (`LiqPayCredential`, `IPaymentProviderCredentialResolver`):
    still accurately describes the gap between the setup guides' aspirational env-var
    names and what the code reads. Self-aware, current, not stale.
  - `docs/ui/blueprints/scheduling-wizard-and-event-calendar-blueprint.md` — "exact
    path to reconcile with `sitemap.md`" — checked `docs/ui/sitemap.md`: the wizard
    route genuinely isn't documented there. This is open **design** work, not doc
    drift; nothing to normalize.
  - `docs/architecture/governance-operating-model.md` — false positive (the phrase
    "TODO markers" appears describing `flowos preplan`'s own feature set, not an
    actual stale marker in this doc).
- **Status:** Closed — verified, no action needed.

### DISC-025 — Corpus-wide Trace ID collision check: 10 pairs found, all legitimate

- **Method:** extracted every `Trace ID:` declaration across all of `docs/`
  (`grep -rhoP '^Trace ID:?\s*(TRC-[A-Z0-9-]+)'`), grouped, found every ID shared by
  2+ files.
- **Finding:** 10 Trace IDs are shared across 2–3 files each. Read every file in
  every pair/triple. All 10 are **legitimate, explicitly self-labeled** relationships
  — companion docs, addenda, or research snapshots sharing their parent's ID by
  design, not undocumented duplicate ownership: e.g. `TRC-PRELAUNCH-001`
  ("analysis companion to `pre-launch-groundwork.md`"), `TRC-DESIGN-CONCEPT-001`
  ("(addendum)" / "Supersedes: prior... same Trace ID"), `TRC-DEPLOY-001`
  ("(operations companion)"). None resemble the mastery-map case (no companion
  language, wrong archive path, genuine two-owner claim) that DISC-019 fixed.
- **Route:** N/A — verified clean, no SafeToApply work generated.
- **Status:** Closed.

### Net for S7

Corpus-wide mechanical checks are clean. A full per-file semantic review of the 278
files added since the plan's snapshot is **not** done and is **not** claimed done —
it remains open, much-larger future work if ever undertaken, likely as its own
multi-session effort rather than a single "S7".

## Next slice

None from the original queue — S1–S7 (as scoped) are all closed. See the plan's
Definition-of-Done re-check below for what this means for the plan's own status.
