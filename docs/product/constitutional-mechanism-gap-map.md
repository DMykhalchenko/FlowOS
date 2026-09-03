# Constitutional Mechanism Gap Map

Trace ID: TRC-MECHANISM-GAP-MAP-001
Status: Updated post-session consolidation (TRC-TRUST-MECH-RES-003..009,
TRC-TRUST-MECH-EDGE-001/002, TRC-OPEN-CORE-RES-001/002, DEC-027 Decided).
Navigator for the platform-hardening phase. Maps each constitutional aspect
to whether a MECHANISM exists, how load-bearing it is, and how irreversible.
This is a map of priorities, NOT a set of decisions. Work each node separately,
slowly, checked against the constitution.
Sourced from (read directly, not memory):
- product-constitution.md (TRC-CONSTITUTION-001)
- trust-economy.md (TRC-TRUST-ECONOMY-001) — 7 invariants
- docs/process/constitution-governance.md (TRC-CONSTITUTION-GOV-001)
- docs/domain/decision-log.md (TRC-DOMAIN-DECISIONS-001) — append-only decision log
  (grows past any number cited here; read the file for the current range)
- trust-mechanism-spec.md (TRC-TRUST-MECH-SPEC-001) — consolidated mechanism spec
- licensing-and-monetization.md (TRC-PRODUCT-LICENSING-001) §17

---

## The phase has changed

Until now: building modules that can be rebuilt. From here: defining mechanisms that
**cannot be changed after release**, because real people's acts accumulate under them
and the founder→community power transfer depends on them. Speed was right before;
care is right now. An error in a UI is fixed in a day; an error in the trust mechanism
poisons everything built on it and cannot be retroactively undone without destroying
trust in trust itself.

## Key finding: two kinds of governance, only one is built

FlowOS has **strong development-process governance** (amendment quorum, CODEOWNERS,
decision-log, CI governance domains). It does **not** yet have **product-invariant
mechanisms** — the machinery that makes the trust invariants true in running code.
The gap is between *declaration* ("Довіра is non-convertible") and *mechanism*
(the data structures + rules that make convertibility structurally impossible).

---

## Legend
- **Mechanism:** EXISTS / PARTIAL / NONE — is there machinery, not just a declaration?
- **Load-bearing:** how much else depends on it (LOW/MED/HIGH/CRITICAL)
- **Irreversible:** once live with real data, how hard to change (LOW/MED/HIGH)

---

## DEFINED WELL (mechanism exists)

| Aspect | Mechanism | Notes |
|---|---|---|
| Constitution amendment | EXISTS | quorum 100%, CODEOWNERS technical enforcement, amendment log |
| Founder→community transfer (process) | PARTIAL | constitution-governance.md's trigger is **ratified, not yet fireable** — DEC-068 (2026-08-19) replaced the void "100 practitioners with Майстер щабель" trigger with a dual-gate skeleton/flesh readiness signal (Option C); the signal can be defined but cannot fire until #1082's Open Core civic-org recipient entity exists. |
| Dev-process governance | EXISTS | architecture/process/traceability/quality checks automated in CI |
| Teacher↔Student relationship | MECHANISM DEFINED | Platform-scoped, directed graph (two independent edges), stored not derived — structural defense against studio capture. Specified in trust-mechanism-spec.md §Teacher↔Student. Implementation in Epic #452. |

> **Resolved 2026-08-19 (was: governance-doc flag).** `docs/process/constitution-governance.md`
> §Expansion policy no longer references Щаблі. DEC-068 ratified the dual-gate readiness-signal
> replacement (`governance-transfer-trigger-blueprint.md` Option C): the trigger is defined but
> deliberately cannot fire before the Open Core civic-org recipient entity exists (#1082). The
> matching Article III-B.2 (weight-parameter quorum) was re-keyed off the active Довіра-bearing
> participant base in the same ratification.

> **Threat split, 2026-08-31 (`docs/product/governance-threat-model.md`).** #1082's civic-org
> recipient entity is scoped to the sale/drift threat (Article II.7) only. It is **not** justified
> by fear of hostile seizure — a sole proprietorship has no shares, board, or membership register to
> forge, and standing up civic-org structures to guard against seizure would create exactly that
> attack surface. Seizure risk is answered operationally (kernel already open, no fund custody,
> data export shipped, trademark in progress, custody separation/mirror/backup still open) — see the
> threat-model doc for the full split and the restated question for the #1411 legal consult.

---

## THE LOAD-BEARING GAPS (declared, no mechanism)

### GAP-1 — Довіра core mechanic: act → ledger → balance
- **Mechanism: PARTIAL — direction established, implementation unblocked.**
  `trust-mechanism-spec.md` (TRC-TRUST-MECH-SPEC-001) defines the target model:
  act → immutable ledger entry → derived balance; telos framing; core loop; invariant
  checks. The act definition is resolved (three contributions: space/Host + knowledge/
  Teacher + presence/Student — physical participation, not payment; see
  trust-mechanism-spec.md §Act). DEC-027 is now Decided (neutral 1.0 weights) so the
  delta engine can be implemented. Implementation has not started.
- **Load-bearing: CRITICAL.** Everything trust-related sits on this.
- **Irreversible: HIGH.** Real people's acts accumulate here; the ledger is immutable
  by invariant 6 — you cannot re-interpret history later.
- Next action: implement TrustLedger aggregate per the spec; encode opaque-ID
  constraint (DEC-022) and no-stored-balance constraint (DEC-017) as aggregate
  invariants; implement with neutral M = 1.0 initially per DEC-027.

### GAP-2 — Trust weights (additive × multiplier) + DEC-027
- **Mechanism: PARTIAL — DEC-027 Decided. Implementation unblocked.**
  Weight model specified in `trust-mechanism-spec.md §Weights`: base delta × multiplier
  M (DEC-024). DEC-027 is now **Decided**: neutral 1.0 weights until a community
  exists; multipliers (altruism, deception context) activate under community governance,
  forward-only. Trust-delta implementation is unblocked. No re-pricing of historical
  acts: the immutable ledger keeps neutral weights for pre-community acts permanently.
- **Load-bearing: CRITICAL.** GAP-1 cannot compute deltas without this.
- **Irreversible: HIGH.** Forward-only weight changes are a hard constraint given the
  immutable ledger; activating multipliers early without community governance would
  violate the constitution.
- Next action: implement trust-delta engine with neutral M = 1.0; externalize weight
  configuration in versioned files covered by CODEOWNERS; document the
  multiplier-activation protocol for when community governance is established.

### GAP-3 — Shared-act / occurrence proof (invariant 2)
- **Mechanism: PARTIAL — CLOSED AT DIRECTION LEVEL. K3 and K5 closed.**
  `trust-mechanism-spec.md` defines the slot-as-pre-signed-contract model; the act
  definition (three contributions); role-in-act rule; group class structure (K5 closed);
  walk-in / commit-on-presence pattern; partial participation = no duration tracking.
  K3 is closed architecturally: domain port IPresenceProof; first impl = mutual human
  confirmation + host anchor; crypto optional later; Shamir rejected with reason.
  K4 (online events) is explicitly deferred; physical model is the working baseline.
- **Load-bearing: HIGH.** Gates every trust signal's validity.
- **Irreversible: MED.**
- Next action: implement the slot-as-contract aggregate and IPresenceProof domain port
  per the spec; first implementation is mutual human confirmation.

### GAP-4 — Порука (guarantor endorsement)
- **Mechanism: PARTIALLY SHIPPED (corrected #4369, 2026-08-24 — this section previously
  read "removed from active design", which was stale against the code).**
  `StudioCollaboration.GrantPoruka()` is live: it records the tenant-scoped endorsement
  and raises a `PorukaGranted` domain event, priced neutral in the TrustLedger's act
  weight config (DEC-020). What remains genuinely absent, and is why "standalone,
  holds nothing else up" is still true: the accountability leg (event → ledger, #4370)
  and the visibility-boost leg (no tenant discovery/ranking mechanism exists to attach
  to yet) — see DEC-020.
- **Load-bearing: LOW** (nothing else depends on the missing legs).
- **Irreversible: LOW.**
- Next action: #4370 (accountability leg); visibility-boost leg stays deferred, no
  task filed — it has no discovery/ranking mechanism to attach to yet.

### GAP-5 — Щаблі (tiers / tier ladder) — REMOVED
- **Mechanism: NONE — and the concept has been removed (trust ≠ mastery).**
  Щаблі (Намір→Учень→Практик→Майстер→Наставник) conflated mastery (an ascending curve)
  with trust (constancy). Trust does not "grow" like mastery; it deepens in constancy.
  Mastery, if ever modelled, belongs in a practice/discipline domain, never in the Довіра
  ledger. Щаблі is removed from the mechanism entirely (RES-007).
  Consequence: the governance-transfer trigger that referenced "100 practitioners with
  Майстер щабель" was void; DEC-068 (2026-08-19) ratified its replacement (see DEFINED
  WELL table note above). The governance transfer itself is still deferred until after
  Open Core legal entity is established — that timing is unaffected by the ratification.
- **Load-bearing: N/A** (removed; what depended on it is now addressed differently:
  governance transfer deferred; weight governance handled by DEC-027 community
  mechanism without tiers).
- **Irreversible: N/A.**

### GAP-6 — Open-source kernel boundary (Article II.5) — RESOLVED IN PRINCIPLE
- **Mechanism: DECIDED IN PRINCIPLE.** See `licensing-and-monetization.md §17`
  (TRC-PRODUCT-LICENSING-001) and resolution logs TRC-OPEN-CORE-RES-001/002
  (were archived to `_archive/product/`, deleted in #4348, recoverable via `git log`).
  Resolved:
  - Kernel/Pro boundary = GitLab-style mono-repo, directory-scoped Pro license, Apache
    kernel runnable standalone.
  - Constitutional CLA (variant В) adopted in principle: rights collected, bound to
    stay open + transfer only to community + never sold.
  Open (lawyer required before first external contribution):
  - CLA legal instrument must be drafted (open-source + Ukrainian civic-org law).
  - Sub-question: future-entity clause now vs DCO bridge — lawyer call.
- **Load-bearing: MED.** Affects licensing from the first commit of trust machinery.
- **Irreversible: HIGH.** Licensing/CLA decisions are very hard to reverse once code
  and contributors exist.
- Next action: engage lawyer to draft the constitutional CLA; define the `pro/` directory
  structure and its LICENSE file before any external contributions or trust-machinery
  commits.

---

## The shape of the gaps: one load-bearing wall (updated)

Dependency chain after session resolutions:

```
weights (GAP-2 — Decided DEC-027) → act→ledger→balance (GAP-1 — unblocked)
                                             ↑
                              shared-act proof (GAP-3 — K3/K5 closed)
                                             ↓
                             governance transfer (deferred post Open Core)
                             trigger TBD — no Щаблі (GAP-5 removed)
```

Порука (GAP-4) removed from dependency chain. Kernel-boundary (GAP-6) resolved in
principle — CLA lawyer work gates first external contribution, not implementation start.

Teacher↔Student relationship: mechanism defined (stored, platform-scoped, directed
graph), not yet implemented. Feeds slot-visibility and notification functions (GAP-3
implementation).

---

## Recommended approach (updated)

The Довіра mechanic (GAP-1 + GAP-2) is now **implementation-unblocked**:
- Act definition resolved (three contributions, role-in-act rule, group class, K5 closed)
- DEC-027 Decided (neutral 1.0 weights; multipliers deferred to community)
- K3 closed architecturally (IPresenceProof domain port; mutual confirmation first)
- Teacher↔Student relationship specified

Recommended implementation order:
1. **TrustLedger aggregate** with neutral weight config (GAP-1 + GAP-2 together).
2. **Slot-as-contract + IPresenceProof** (GAP-3 — mutual confirmation first; K4 online
   stays deferred).
3. **Teacher↔Student relationship** (platform-scoped directed graph; feeds slot-visibility
   and notification routing).
4. **CLA / kernel boundary** (GAP-6 — engage lawyer before first external contribution;
   can run in parallel with trust engine implementation).
5. **Governance transfer trigger** — deferred. Design after Open Core legal entity
   exists; must not use Щаблі or seniority-based criteria.

Each node: implement spec → domain unit tests → invariant checks against trust-economy
and constitution → integration test. The ledger is immutable once live — no corrections
without destroying trust in trust itself.

---

## What this map is for

A navigator for the hardening phase. Before building any trust machinery, consult
this map: is the aspect declared-only or mechanised? how load-bearing? how irreversible?
Work the load-bearing wall first, one node at a time, checked against the constitution.
Update this map as each gap moves from NONE → mechanism defined → implemented.
