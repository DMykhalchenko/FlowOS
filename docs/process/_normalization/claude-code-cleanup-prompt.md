# Claude Code Cleanup Prompt — docs-cleanup T6 (Normalization Execution)

Trace ID: TRC-DOCS-NORM-CLEANUP-001
Status: Executable prompt for Claude Code. Continues docs-cleanup (T3 trace-map, T4 skills);
this is **T6** — executes the fixes diagnosed by the normalization session (S1–S5).
Mode: **conservative (A)** — fix contradictions, archive ONLY historical material, regenerate
the index. Do NOT merge sibling docs (S5 showed "duplicates" are legitimate source→translation
/ layer splits; compression comes from a clean index, not fewer files).

**YOU (Claude Code) own the full process: task → work → PR. Nothing reaches remote except via PR.**
The normalization artifacts under `docs/process/_normalization/` were authored in a chat session
that had NO GitHub access — they are currently uncommitted local files. Part of YOUR job is to bring
this work into the repo properly through the `flowos-github` procedure below. Do not assume any issue
exists yet; create it.

Inputs (read these first, they are the diagnosis):
- docs/process/_normalization/discrepancy-register.md (TRC-DOCS-NORM-REGISTER-001) — DISC-001..019
- docs/process/_normalization/settlement-and-entitlement-resolutions.md (TRC-DOCS-NORM-S4-001) — RES-S4
- docs/process/_normalization/documentation-review-normalization-plan.md? (NOTE: the plan lives at
  docs/process/documentation-review-normalization-plan.md, TRC-DOCS-NORM-001) — the plan

Ground rules (do not violate):
- **Constitutional docs are never edited here** — product-constitution.md, trust-economy.md,
  constitution-governance.md, vision.md. Their changes are governance/quorum (Section B = draft only).
- **One source of truth per category** (context-routing.md). Fix drift; do not duplicate.
- **Append-only history**; supersede, never silently rewrite settled records.
- **Code terms unchanged**: Practitioner / Studio / Student (facets), Host. No new model terms.
- After every file edit run `./dev.ps1 fast`; never `--no-verify`. **Tasks via `flowos-github`, never raw gh.**
- Distinguish OUTDATED-HISTORICAL (safe to archive) from CONTRADICTORY-BUT-LIVE (must FIX, never
  archive — they are still rank-1 sources the code references).

---

## SECTION 0 — PROCESS (do this FIRST; the whole T6 runs through flowos-github)

Activate tooling, then create the work items BEFORE touching any file:

```sh
. ./scripts/tooling/activate.ps1
```

1. **Create the epic** (via `flowos-github`, not raw gh): "docs-cleanup T6 — normalization execution".
   - type:epic, priority per your triage, milestone = the docs/process milestone (or current active).
   - Trace Scope: TRC-DOCS-NORM-CLEANUP-001. Coverage Goal: DISC-001..019 resolved/routed.
2. **Create child tasks** under the epic (parent relation required), one per coherent unit:
   - **T6-1** Facet rewrite of role model (DISC-011 + DISC-018 + DISC-015 facet parts) — authz-model,
     settings-ux, both IA docs, place-schema. Command/Query Scope: none (docs); Invariants: INV-AUTH-001.
   - **T6-2** Split + rename mastery-map (DISC-016) — taxonomy/qualities keep, Щаблі/"mastery" remove.
   - **T6-3** Settlement contour docs (DISC-014 + A6 entitlement) — payment-patterns offline + rent-fact;
     entitlement→Memberships/internal-credit mapping note.
   - **T6-4** Trust-doc hygiene (DISC-002 multiplier note, DISC-004 §Act presence, DISC-006 Порука
     deferral, DISC-010 archive marker) — SEE the constitutional-adjacency caveat on trust-economy.md.
   - **T6-5** Governance DRAFT task (DISC-001) — type:task, produces a governance proposal document only,
     edits NO constitutional file. (This task's deliverable is the draft + a governance issue, per §B.)
   - **T6-6** Regenerate index/trace-map + commit the `_normalization/` artifacts (Section E + bring the
     chat-authored normalization docs into the repo).
   - Each task needs: type/priority/milestone/parent, Trace IDs, and the per-type required fields.
3. **Start work** on the epic/first task: `flowos-github work start --issue <N>` (creates branch
   `<prefix>/<slug>-<N>`, sets In Progress). Use one branch for the epic or a branch per child per your
   convention — but everything lands via PR, never direct to remote.

Only after the task(s) exist and a branch is checked out do you proceed to Sections A–E.

---

## SECTION A — FIX (live rank-1 sources; repair, do NOT archive)

### A1. DISC-011 — dissolve legacy role-as-account-type model into facets + host-representation
The legacy Studio roles (StudioOwner, StudioAdmin, Instructor, Receptionist, Client) appear as
identities across FIVE docs. Rewrite each to the facet model:
- **Mapping:** Client → **Student facet**; Instructor → **Teacher facet**; StudioOwner → **Host facet**.
- **Receptionist / host staff → physical REPRESENTATION of the Host.** NOT an actor, NOT a facet,
  NOT a tenant role. Host may use unlimited staff (need not be in the product), bearing no trust
  responsibility, not direct participants. Staff perform ONLY the Host's part of the presence-key,
  adding NO independent confirmation (anti-gaming: a Host cannot fabricate presence via staff;
  fabrication still needs the other real participants — EDGE-001 holds).
- **Dimension 2 (real authz) stays ONLY platform-level** (PlatformOwner/Admin/Billing/Support).
  Tenant "Studio roles" are NOT reinterpreted as tenant authz grants — they dissolve.
- Files to edit:
  - `docs/architecture/authorization-model.md` — reframe Studio roles; keep platform roles + scope model.
  - `docs/ui/settings-ux.md` — rewrite the role visibility table to gate by facet + (platform) authz;
    **KEEP** the Account(per-user) vs Studio(per-tenant) two-domain split and the "platform billing
    separate from studio↔client payments" rule (both correct).
  - `docs/product/information-architecture.md` and `docs/ui/information-architecture.md` — rewrite
    route-group/nav-visibility/persona tables to facets + host-representation.
  - `docs/domain/place-characteristics-schema.md` — see A2.
- Tenant self-configuration (studio settings/notifications) = a mode within the Host facet.
- **Watch for code impact:** authorization-model.md describes roles that may have matching policy/
  permission code in `src/`. If the rewrite implies code changes, scope them honestly into T6-1 (or a
  follow-up) — do not leave docs and code contradicting each other.

### A2. DISC-015 — place-schema: facet framing + NAP/address home
- Reframe "System matches Practitioner expectations against Studio declarations" as **Host-facet
  declares / Teacher-facet expects**. Handle the **host==teacher collapse** (teacher in own space:
  the place is simply theirs; no self-match).
- Reconcile address home: SEO architecture-guide stores NAP (Name/Address/Phone) on the **Tenant**
  aggregate, but geo/address belongs to the **Host facet** (DISC-008) and a solo host-person may have
  no org-Tenant. Decide/author where address lives for solo-host vs org-studio (likely: address on
  the Host facet / place value object, Tenant carries org-NAP when an org exists). Do not break the
  existing SEO `LocalBusiness` schema which reads Tenant NAP — keep it sourced from one place.

### A3. DISC-016 — split mastery-map.md (keep taxonomy + у-син, REMOVE "mastery"/Щаблі), rename
- **KEEP:** the у-син **discipline taxonomy** (5 element-cluster → colour) as the live practice-domain
  source — it groups disciplines (common vector) and gives a **graphical representation of a person's
  qualities** (colour/aura: saturation from Довіра, glow from repetitions; a VIEW, inv-4 safe). It
  drives the onboarding element picker, place-schema discipline match, and all three facet feeds.
  De-kanji per the product decision (no 五行/glyph/忍 in UI; the element clustering logic may remain
  as internal grouping rationale).
- **REMOVE:** the concept of **"mastery" (Щаблі)** — the named ladder (Намір→Майстер) and the
  Учень/Наставник mechanics ("an Учень cannot have an Учень", "Наставник derived from учні"). RES-007
  removed Щаблі (trust ≠ mastery); this is not optional. The map stays a qualities colour-view WITHOUT
  named stages.
- **RENAME** the file (it no longer describes mastery): suggest `discipline-taxonomy.md` or
  `practice-qualities-map.md` — **surface the chosen name to the owner for approval** before finalising.
- Update references: place-characteristics-schema.md, onboarding-spec.md §Step 1,
  human-first-model-spec.md §HF-7, and annotate decision-log DEC-026.

### A4. DISC-002 — multiplier shown as live; add the DEC-027 neutral-until-community note (2 places)
- In `docs/product/trust-economy.md` §"Act Weight Model — Multiplicative" AND in
  `docs/domain/place-characteristics-schema.md` (the "free space = altruistic act × M > 1.0" note),
  add an explicit pre-community-state note matching INV-TRUST-008 / DEC-027: the multiplier model is
  defined but **forced neutral (M = 1.0) until community governance**, forward-only, no retroactive
  re-pricing. Ontology (multiplier exists) and phase (=1.0 now) coexist.
- NOTE: trust-economy.md is constitutional-adjacent — this is an ADDITION consistent with an existing
  DEC, not an amendment. If your process treats trust-economy.md as constitution, route to Section B
  instead. (It carries the 7 invariants, so confirm before editing; safest = governance review.)

### A5. DISC-014 — payment-patterns.md: add offline mode + rent-as-fact
- Add an **offline / recorded-fact** settlement mode: no funds moved or held by the system; settlement
  status is a recorded FACT (cash/outside-system). Keep the existing online LiqPay workflow.
- Add the **teacher→host rent** flow as a **recorded fact on the teacher↔host edge** (option C), NOT a
  platform payment lane (PRINCIPLE-001: the system surfaces ordinary settlement, does not execute/hold
  it). No third INV-PAY lane.
- Reconcile "credits/**wallet**" wording: internal **credit = state/right (entitlement)**, NOT a money
  balance. Verify the code is not a money-balance wallet (see A6).

### A6. Entitlement mapping (no new entity)
- Confirm and document that **"entitlement" maps onto existing concepts**: "owed a session" (reschedule)
  → Payments **internal credit**; "lifetime / N-session pass" → **Memberships**. Hard boundary:
  non-transferable, non-tradeable, holds STATE not money (else quasi-currency + Article II risk).
  Verify Memberships + Payments-internal-credit hold a right/state, not a money balance. Do NOT
  introduce a new aggregate or term.

### A7. Terminology / hygiene fixes (low risk)
- DISC-004: align `trust-mechanism-spec.md` §Act table — student contribution = **presence**, not
  "Payment/resource" (matches the spec's own sequence diagram and trust-economy §Public Act).
- DISC-006: add a deferral note to `trust-economy.md` §Порука ("designed, deferred post-MVP; co-signed
  risk, not balance transfer; see gap-map GAP-4"). (Same constitutional-adjacency caveat as A4.)
- DISC-010: extend the CONSOLIDATED marker on `_archive/trust-model-drafts-framing.md` — note the
  provisional sorting was superseded by the spec (e.g. TrustRank provisional KEEP → REMOVED).
- DISC-018: fix `docs/ui/information-architecture.md` Trace-ID ownership — it should **reference**
  TRC-UX-IA-001 (owned by product/IA) and **own** only TRC-UI-BLUEPRINT-001 (clears the trace-map
  collision).

---

## SECTION B — GOVERNANCE (draft only; quorum executes, NEVER Claude Code silently)

### B1. DISC-001 — Щаблі residue in the constitutional layer
Щаблі are removed (RES-007) but still load-bearing in the constitution. **Do not edit these files.**
Draft (do not apply) replacement language for owner + quorum:
- `product-constitution.md` Article III-B.2 — replace "quorum of actors who reached Майстер щабель"
  with: **trust weights are formed by a poll of participants** (actors who earn and spend trust);
  principle fixed = participants not platform; poll mechanics (channel/form/threshold/quorum) adaptive;
  poll forms **weight parameters only**, never the trust of specific actors (inv-2 boundary);
  participation threshold = a matter of poll mechanics with a required anti-gaming (vote-stuffing
  resistance) property.
- `constitution-governance.md` Expansion — retire the "100 practitioners with Майстер щабель" trigger;
  the contributor-ownership path already exists ("external open-source contributor with 5+ merged PRs").
- `trust-economy.md` §"Trust Milestones — Щаблі" — archive as a trust mechanism OR relocate "mastery"
  to the practice/discipline domain (the de-kanji'd taxonomy, A3), per quorum. (mastery ≠ trust.)
Deliverable (task T6-5): a governance proposal document (e.g. under docs/process/ or a governance issue
via `flowos-github`) carrying this draft, NOT edits to the constitutional files.

---

## SECTION C — ARCHIVE (historical only — safe; verify before moving)
- The trust RES-logs are ALREADY archived/consolidated (S2 confirmed markers). No further trust archive.
- Before archiving anything: confirm it is OUTDATED-HISTORICAL (a superseded record), NOT
  CONTRADICTORY-BUT-LIVE (a rank-1 source the code/refs still use). When in doubt, FIX, do not archive.
- Candidate check (verify, do not assume): any superseded draft/blueprint already replaced by a
  consolidated spec. If none, Section C is a no-op — that is fine.

---

## SECTION D — OWNER ACTION ITEMS (not the agent's to decide; surface, don't perform)
- Record the **G0 market-thesis go/no-go** in `market-thesis.md` (owner stated conversations were held;
  G0 asks for the recorded outcome; currently unrecorded).
- Approve the **mastery-map rename** (A3).
- Confirm **entitlement → Memberships + internal-credit** mapping (A6), no new wallet.
- у-син element clustering stays as internal grouping (already chosen by owner: keep, de-kanji'd).
Surface these in the PR description as owner-decisions-needed; do not block the doc fixes on them where
a fix is independent.

---

## SECTION E — AFTER FIXES: regenerate the agent-facing map (this is the "compression")
The real simplification for agents is a clean index + one-source-per-category, NOT fewer files.
After Sections A/C land and `./dev.ps1 ci` is green:
1. `flowos-context index build` — rebuild `.tmp/flowos/context-index/`.
2. `flowos-context guide build` — rebuild the guide agents read at session start.
3. Regenerate `docs/trace-map.md` (the T3 artifact) so path→TraceID→topic reflects renames
   (mastery-map → new name) and the cleared Trace-ID collision (A7/DISC-018).
4. Mark `documentation-review-normalization-plan.md` Status: S1–S5 complete; T6 executed.
5. **Commit the chat-authored normalization artifacts** (`docs/process/_normalization/*` and the plan)
   as part of this work so they enter the repo via the PR (they are currently uncommitted local files).

---

## SECTION F — FINISH (open the PR via flowos-github)
Run the fast check, then finish through the tool (never `gh pr create` directly):

```sh
./dev.ps1 ci
flowos-github work finish --issue <N>      # or: flowos-github pr open --issue <N>
```
PR body MUST contain the required sections: `## Summary`, `## Related Issues`, `## Scope / Impact`,
`## Validation`, `## Traceability`, `## Notes`; with `Trace IDs:` (incl. TRC-DOCS-NORM-CLEANUP-001 and
the DISC IDs), `Commands run / reason not run:`, and `Closes #N` / `Related: #N`. The pre-commit hook
runs `./dev.ps1 fast`; never bypass with `--no-verify`.

---

## Verification checklist (before opening the cleanup PR)
- [ ] Epic + child tasks created via flowos-github; branch checked out; nothing pushed direct to remote.
- [ ] No constitutional file edited in Section A (only governance draft in B / task T6-5).
- [ ] Facet model consistent across authz / settings / IA×2 / place (DISC-011); code impact handled.
- [ ] No "Studio role as identity" remains; Receptionist = host representation everywhere.
- [ ] mastery-map split: taxonomy/qualities kept, Щаблі/"mastery" removed, file renamed (owner-approved).
- [ ] DEC-027 neutral-multiplier note present where multipliers are shown (DISC-002).
- [ ] payment-patterns has offline mode + rent-as-fact; no money-wallet (DISC-014/A6).
- [ ] Trace-ID collision cleared (DISC-018); trace-map + context-index regenerated.
- [ ] `_normalization/` artifacts committed into the repo via this PR.
- [ ] `./dev.ps1 ci` green; PR body has all required sections; PR opened via flowos-github.
