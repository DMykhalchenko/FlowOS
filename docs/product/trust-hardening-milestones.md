# Trust-Hardening Milestones — Sequencing the Load-Bearing Wall

Trace ID: TRC-TRUST-HARDENING-MILESTONES-001
Status: Proposed milestone sequence (M6–M9) that converts the **SETTLED** items of the
platform-hardening roadmap into deliverable milestones, honours the **DEFERRED** items as
sequenced-later nodes, and respects the **UNVERIFIED** empirical question as a go-live gate.
This is a *plan of record proposal* for review — it does not create GitHub milestones/issues;
those follow on approval. Mechanisms here are load-bearing and largely irreversible: care, not speed.
Related (read directly, not from memory):
- platform-hardening-roadmap.md (TRC-HARDENING-ROADMAP-001) — the map this sequences
- constitutional-mechanism-gap-map.md (TRC-MECHANISM-GAP-MAP-001) — GAP-1..6, load/irreversibility
- trust-mechanism-spec.md (TRC-TRUST-MECH-SPEC-001) — current-truth mechanism + target diagrams
- design-method-bias-and-counterweights.md (TRC-DESIGN-METHOD-001) — the empirical-gate guard
- market-thesis.md (TRC-MARKET-THESIS-001) — the thesis Gate G0 validates
- TRC-OPEN-CORE-RES-001, TRC-OPEN-CORE-RES-002 — were _archive/product/open-core-resolution-kernel-boundary.md, _archive/product/open-core-resolution-cla.md; deleted with the rest of _archive/ in #4348, recoverable via `git log`
- docs/domain/decision-log.md — DEC-017, DEC-022, DEC-023, DEC-024, DEC-025, DEC-027
- Epic #452 (act taxonomy / per-role ledger projection)

---

## The finding this plan addresses

FlowOS carries **two roadmap layers**, and only one is sequenced into milestones:

| Layer | Where it lives | State |
|---|---|---|
| **Operational SaaS** (studio booking software) | GitHub milestones M0–M5 | M0–M3 closed; M4 effectively done (0 open); **M5 "Practitioner Platform" active** — open issues are UI/brand/deploy/Content-Hub, *not* trust machinery |
| **Constitutional / trust mechanism** (the load-bearing wall) | platform-hardening-roadmap.md + gap-map + trust-spec | **Settled in principle, implementation-unblocked, but NOT sequenced into any milestone** beyond Epic #452's documentation scope |

The hardening roadmap is deliberately *"a map… NOT a task list."* This document is the missing
bridge: it turns that map into an M6–M9 sequence framed as the **Trust-Hardening phase**, the next
major phase after the operational platform (M5) stabilises. Cleanup (the roadmap's step 1) is already
done — the resolution logs were consolidated into the specs and archived.

## Three constraints every milestone here obeys

1. **Irreversibility.** The Довіра ledger is immutable once live (invariant 6). Per the gap-map's
   "the phase has changed": an error in UI is fixed in a day; an error in the trust mechanism poisons
   everything built on it and cannot be retroactively undone. Each node runs **spec → domain unit
   tests → invariant checks against trust-economy + constitution → integration test** before go-live.
2. **The empirical gate.** "Talk to three real people in Kyiv" is the roadmap's single highest-leverage
   next action and an explicit precondition. Per the design-method guard, models strain-test decisions
   *before* contact but never replace it; when a model and a real person disagree, the real person wins.
   → Gate **G0** gates **irreversible go-live**, not design. The reversible blueprint/domain work may
   proceed in parallel with G0 — that is precisely the bias-guard "before contact" work.
3. **The dependency chain** (gap-map): `weights (GAP-2) → ledger (GAP-1) → proof (GAP-3) →
   relationship → governance transfer (deferred)`, with Open Core (GAP-6) running in parallel and
   gating the *first external contribution* rather than implementation start.

---

## Sequence overview

```mermaid
flowchart TD
    G0["⛳ Gate G0 — Market-thesis validation<br/>3+ real practitioners/students · falsification criteria<br/>(empirical, non-code · gates GO-LIVE, not design)"]

    M6["M6 — Довіра Foundation<br/>GAP-1 + GAP-2<br/>TrustLedger aggregate · immutable ledger · derived balance<br/>neutral M=1.0 delta engine · versioned weight config"]
    M7["M7 — Acts & Proof of Participation<br/>GAP-3 + Epic #452 + Teacher↔Student<br/>slot-as-contract · IPresenceProof · role-in-act · group class<br/>per-role projection · platform-scoped relationship graph"]
    M8["M8 — Open Core & Legal Contour<br/>GAP-6<br/>pro/ directory + LICENSE · kernel-standalone arch test<br/>constitutional CLA (lawyer) · civic-org entity prep"]
    M9["M9 — Governance Transfer (deferred node)<br/>replacement maturity trigger (NO Щаблі) · quorum amendment<br/>founder→community"]

    G0 -. gates go-live .-> M6
    M6 --> M7
    M8 -. parallel · gates 1st external contribution .-> M6
    M7 --> M9
    M8 --> M9
    G0 -. validated thesis .-> M9

    BL["Deferred backlog (unblock-later, not milestones):<br/>K4 online events · Порука guarantor<br/>multiplier activation (needs community) · K3 crypto layer"]
```

---

## Gate G0 — Market-thesis validation (decision gate, not a build milestone)

**Why first.** The whole trust-hardening investment assumes the venue-power-trap thesis holds.
Heavy, irreversible trust-engine build before empirical contact is exactly the failure mode the
design-method guard names: rigour as an escape from the vulnerability of real contact.

- **Task:** structured conversations with **3+ real Kyiv practitioners/students** (not personas).
- **Pre-commit falsification criteria:** name, in writing, what would falsify the thesis *before*
  the conversations — e.g. "if N teachers say the studio suits them fine, the product changes / does
  not change because ___." Conviction-driven outcomes must be labelled as such honestly.
- **Output:** a **go / no-go / adjust** decision recorded in `market-thesis.md` (and decision-log if
  it changes a commitment).
- **Parallelisable now (reversible):** the M6 and M7 domain blueprints below may be authored during
  G0 — they guard bias before contact and cost nothing irreversible.

---

## M6 — Довіра Foundation (Trust Ledger Core)

**Maps:** GAP-1 (act→ledger→balance) + GAP-2 (weights + DEC-027). **Load-bearing: CRITICAL.
Irreversible: HIGH.** Go-live gated by G0.

**Blueprint:** `docs/architecture/domain/trust-ledger-blueprint.md` (TRC-TRUST-LEDGER-001) — **authored** (#1084). Key finding: the existing `TrustLedger` code has drifted from current-truth (embedded Щаблі, caller-supplied deltas, non-opaque IDs, placeholder weights), so M6 is *hardening before go-live*, not greenfield.
- TrustLedger aggregate; append-only `LedgerEntry`; balance **derived** from the ledger, never stored
  as a mutable field (DEC-017, invariant 6).
- Opaque-ID constraint (DEC-022) and no-stored-balance constraint (DEC-017) encoded as aggregate
  invariants.
- Delta engine `Δ = base_delta(act_type) × M(act_attributes)` with **neutral M = 1.0** (DEC-027);
  multipliers off until a community governs them, forward-only, no retroactive re-pricing.
- Weight configuration externalised in **versioned files under CODEOWNERS**; multiplier-activation
  protocol documented for when community governance exists.
- The system records facts; no automated pipeline emits a trust delta as its own act (invariant 3 /
  DEC-023).

**Example tasks (leaf issues, to be drafted on approval):**
- TrustLedger aggregate + invariants (immutability, append-only, opaque ID).
- `LedgerEntry` value object; derived-balance read model / query.
- Neutral-weight delta engine; versioned weight-config infrastructure under CODEOWNERS.
- Invariant tests: immutability, **no decay** (trust ≠ mastery, RES-007), no stored balance,
  no system-as-judge.
- Tenant + platform-scope tests (ledger lives at Person level; facets don't split it).

---

## M7 — Acts & Proof of Participation

**Maps:** GAP-3 (shared-act / occurrence proof) + Epic #452 (act taxonomy, per-role projection) +
RES-009 (Teacher↔Student relationship). **Load-bearing: HIGH. Irreversible: MED.** Depends on M6.

**Blueprints to author:**
- `docs/architecture/domain/act-and-presence-blueprint.md`
  - Slot = **pre-signed contract** authored by the Host at creation; presence-key collects signatures
    onto it; a missing part = **recorded non-fulfilment of a known contract**, not a mystery failure.
  - `IPresenceProof` domain port; **first impl = mutual human confirmation + Host as witness anchor**
    when independent (survives dead-phone and combined-roles tests). Crypto is a later optional impl
    of the same port (signature aggregation, never Shamir).
  - Role-in-act rule (one person = one role per act); walk-in commit-on-presence; group class = N acts
    sharing Host + Teacher (Teacher↔Host edge once per session).
  - Trust moves only on **nature-matched edges**: student↔teacher (knowledge), student↔host &
    teacher↔host (space). **No student↔student edge** — the critical anti-gaming property.
  - Presence-key ≠ quality verdict: occurrence recorded; trust movement is separate, optional,
    per-participant.
- `docs/architecture/domain/practitioner-client-relationship-blueprint.md`
  - **Stored, not derived**, platform-scoped directed graph (`IPlatformOwned`, no `TenantId`) — the
    structural defense against studio capture; market-thesis made concrete.
  - Two independent edges (teacher→student, student→teacher); each side severs its own.
  - Three functions: student sees hosts with their teacher's slots; teacher sees "my students";
    teacher notifies in-product via `INotificationChannel` — a **channel right, not contact data**
    (Article II, no data-as-asset; student controls the inbound edge).
  - **Edge ≠ ledger:** severing a relationship never rewrites act history.

**Example tasks (leaf issues, to be drafted on approval):**
- Slot/Contract aggregate; presence-key assembly + non-fulfilment recording.
- `IPresenceProof` port + mutual-confirmation implementation; host-anchor witness rule.
- Optional weighted trust-act wiring into the M6 ledger.
- Per-role ledger projection (#452): trust-as-teacher ≠ trust-as-student over one ledger.
- Relationship aggregate + directed edges; in-product notification channel right.
- Anti-gaming edge tests (no student↔student; group-class edge counts; role-in-act independence).

---

## M8 — Open Core & Legal Contour

**Maps:** GAP-6 (kernel boundary + CLA). **Load-bearing: MED. Irreversible: HIGH (licensing/CLA).**
Runs **parallel** to M6/M7; gates the **first external contribution** and the first trust-machinery
commit, not implementation start.

**Blueprint to author:** `docs/architecture/open-core-boundary-blueprint.md`
- GitLab-style mono-repo: kernel Apache 2.0 (open forever, II.5), Pro isolated in a dedicated
  directory (`pro/` — name TBD) under a separate commercial license; boundary runs by **directory**.
- Build/packaging keeps the Apache kernel **installable and runnable without** the Pro directory.
- Feature flags = packaging/rollout, **not** the license boundary (the directory + license is).

**Example tasks (leaf issues, to be drafted on approval):**
- Define `pro/` directory structure + its `LICENSE`.
- Architecture test enforcing **kernel-runs-without-pro** (no kernel→pro reference).
- **Constitutional CLA, variant В** — lawyer engagement (open-source + UA civic-org law). External /
  non-code task; necessary from the first external contribution (rights collected but bound: stays
  open, transfers only to the community civic org, never sold).
- Civic-org **future-entity sub-question**: (a) CLA now naming "a civic organisation to be
  established" vs (b) DCO bridge → constitutional CLA on registration. Lawyer call.
- Reconcile licensing §3–5 (studio-centric) with §16 (practitioner-first, canonical) — mostly cleanup.

---

## M9 — Governance Transfer (deferred major node)

**Maps:** the roadmap's deferred governance transfer. The void Щаблі trigger (GAP-5 removed) was
**resolved 2026-08-19** — DEC-068 ratified its replacement; see below. **Load-bearing: HIGH.
Irreversible: HIGH.** Gated on the M8 civic-org legal entity and a validated G0 thesis (transfer
assumes there is a community worth transferring to).

**Blueprint (authored + ratified):** `docs/process/governance-transfer-trigger-blueprint.md`
- Replacement trigger **decided**: dual-gate non-seniority readiness signal (Option C, DEC-068,
  2026-08-19) — skeleton (act-earned CODEOWNERS + founder-independent delivery automation) **and**
  flesh (participants with sustained Довіра constancy) both cross owner-set thresholds; the signal
  obliges the owners to convene, the transfer decision itself stays deliberative.
- `constitution-governance.md` §Expansion row 1 and `product-constitution.md` Article III-B.2 were
  amended via Article V quorum in the same ratification (see Amendment History 1.1).

**Example tasks (leaf issues, still open):**
- Set the signal's actual thresholds (N, M, window) — deferred by DEC-068 to "the ratifying quorum
  when first reviewed," not fixed at ratification time.
- Establish the civic-org legal entity (CLA transfer recipient) — #1082, still the real blocker on
  the trigger *firing*, unaffected by this ratification.

---

## Deferred backlog (tracked, not milestones yet)

Carried per the hardening roadmap's "DELIBERATELY DEFERRED" table — each unblocks on a named signal:

| Item | Unblocks when |
|---|---|
| **K4 — Online events** | Physical model validated + online demand real; needs separate proof-of-participation (no physical Host anchor). |
| **Порука (guarantor)** | Post-MVP; standalone, holds nothing else up. As co-signed risk, never balance transfer. |
| **Multiplier activation** (altruism/deception weights) | A community exists to govern them (forward-only). |
| **K3 crypto layer** | Proof must survive leaving the platform — identity-preserving signature aggregation, never Shamir. |

---

## What this document is for

A reviewable sequencing proposal. On approval, the next step is to create the M6–M9 GitHub milestones
and one Epic per milestone via `flowos-github` (creates only through the tool), then decompose leaf
Features/Tasks per milestone — starting with M6 — via the issue planner. Until then, nothing is
created in GitHub; this is the plan of record under review.

## Meta-note (from the design-method guard)

The wall stands; it can wait. Sequence it from curiosity, not from anxiety that it stalls without you.
Income vs meaning stays a personal decision to make calm and not alone. Real people override models —
Gate G0 is where that rule has teeth.
