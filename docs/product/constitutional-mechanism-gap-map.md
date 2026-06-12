# Constitutional Mechanism Gap Map

Trace ID: TRC-MECHANISM-GAP-MAP-001
Status: Navigator for the platform-hardening phase. Maps each constitutional aspect
to whether a MECHANISM exists, how load-bearing it is, and how irreversible.
This is a map of priorities, NOT a set of decisions. Work each node separately,
slowly, checked against the constitution.
Sourced from (read directly, not memory):
- product-constitution.md (TRC-CONSTITUTION-001)
- trust-economy.md (TRC-TRUST-ECONOMY-001) — 7 invariants
- constitution-governance.md (TRC-CONSTITUTION-GOV-001)
- decision-log.md (TRC-DOMAIN-DECISIONS-001) — DEC-001..028
- trust-mechanism-spec.md (TRC-TRUST-MECH-SPEC-001) — consolidated mechanism spec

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
| Founder→community transfer (thresholds) | PARTIAL | constitution-governance.md sets thresholds — but they depend on Щаблі which has no mechanism (see GAP-5) |
| Dev-process governance | EXISTS | architecture/process/traceability/quality checks automated in CI |

---

## THE LOAD-BEARING GAPS (declared, no mechanism)

### GAP-1 — Довіра core mechanic: act → ledger → balance
- **Mechanism: PARTIAL — direction established.** `trust-mechanism-spec.md`
  (TRC-TRUST-MECH-SPEC-001) defines the target model: act → immutable ledger entry →
  derived balance; telos framing; core loop; invariant checks. Implementation has not
  started. The Намір/Commitment/event work (`intent-commitment-event-spec.md`) gives
  ONE class of act a mechanism; the general act→ledger→balance engine is still unbuilt.
- **Load-bearing: CRITICAL.** Everything trust-related sits on this.
- **Irreversible: HIGH.** Real people's acts accumulate here; the ledger is immutable
  by invariant 6 — you cannot re-interpret history later.
- Next action: implement TrustLedger aggregate per the spec; encode opaque-ID
  constraint (DEC-022) and no-stored-balance constraint (DEC-017) as aggregate invariants.

### GAP-2 — Trust weights (additive × multiplier) + DEC-027
- **Mechanism: PARTIAL — direction established, implementation blocked.** The weight
  model is specified in `trust-mechanism-spec.md`: base delta × multiplier M, with
  M derived from objective act attributes (DEC-024). Community governance is the
  decided approach (DEC-027). **DEC-027 exists in decision-log.md as status Proposed**
  (not missing; not yet Decided). Implementation of any trust delta is blocked until
  DEC-027 transitions to Decided.
- **Load-bearing: CRITICAL.** GAP-1 cannot compute deltas without this.
- **Irreversible: HIGH.** Changing weights after acts exist re-prices history; forward-only
  application is a hard constraint given the immutable ledger.
- Next action: resolve DEC-027 (community governance mechanism design); publish initial
  weight parameters as versioned, publicly auditable configuration before any delta
  implementation ships.

### GAP-3 — Shared-act / occurrence proof (invariant 2)
- **Mechanism: PARTIAL — CLOSED AT DIRECTION LEVEL.** `trust-mechanism-spec.md`
  defines the slot-as-pre-signed-contract model: Host's part at slot creation +
  Practitioner's part on arrival + Client's part on recorded presence → presence-key
  assembled = act occurred. OPEN-K2 (brittleness) is resolved. OPEN-K3 (literal
  keypair crypto vs domain abstraction) and OPEN-K5 (group class quorum) remain. Online
  events (OPEN-K4) are explicitly deferred; physical model is the working baseline.
- **Load-bearing: HIGH.** Gates every trust signal's validity.
- **Irreversible: MED.**
- Next action: implement the slot-as-contract aggregate and presence-key assembly per
  the spec; resolve K3 before building any signature machinery.

### GAP-4 — Порука (guarantor endorsement)
- **Mechanism: NONE.** Mentioned in trust-economy as tenant-level endorsement. No
  model, no rules, no relation to Довіра deltas.
- **Load-bearing: MED.**
- **Irreversible: MED.**

### GAP-5 — Щаблі (tiers / Майстер-щабель)
- **Mechanism: NONE — and it is a hidden dependency.** constitution-governance.md
  **depends** on Щаблі ("100 practitioners with Майстер щабель" gates community
  ownership), but how a щабель is reached / derived from Довіра is undefined.
- **Load-bearing: HIGH.** The founder→community power transfer references a quantity
  that has no mechanism — a hidden cycle (governance ← щаблі ← Довіра ← weights).
- **Irreversible: MED-HIGH.** Tiers granted then redefined = removing status people earned.

### GAP-6 — Open-source kernel boundary (Article II.5)
- **Mechanism: NONE.** Constitution promises the kernel (incl. "Довіра ledger
  mechanics") stays open-source permanently; Pro/Enterprise may be proprietary. But
  the kernel-vs-Pro split, separate codebases, and CLA are not defined by mechanism.
- **Load-bearing: MED.** Affects licensing from the first commit of trust machinery.
- **Irreversible: HIGH.** Licensing/CLA decisions are very hard to reverse once code
  and contributors exist.

---

## The shape of the gaps: one load-bearing wall

These are **not independent features.** They converge on the Довіра mechanic and
chain upward:

```
weights (GAP-2) → act→ledger→balance (GAP-1) → Щаблі (GAP-5) → governance transfer
                         ↑                                         ("New Harmony
              shared-act proof (GAP-3)                            without illusions")
```

Pull the Довіра mechanic and everything up to governance moves. This is one connected
subsystem and it is the platform's load-bearing wall. It is also the first thing that
**cannot be rebuilt**, because irreversible acts of real people accumulate under it.

Порука (GAP-4) hangs off Довіра; kernel-boundary (GAP-6) is orthogonal but gates
licensing of all the above.

---

## Recommended approach (not decided — for owner confirmation)

Do **not** design all of this at once — that would be the speed error this phase
forbids. Instead, take the **one load-bearing wall — the Довіра mechanic
(act → ledger → balance → weights, GAP-1 + GAP-2)** — and work it as thoroughly as
human-first was worked: scenarios → open questions one at a time → resolutions checked
against each invariant → a domain spec. The rest (Щаблі, Порука, kernel-boundary)
hangs off it and clarifies once the core engine stands.

Order of work, by dependency:
1. **GAP-1 + GAP-2 together** (the engine and its weights — inseparable).
2. **GAP-3** (occurrence proof — feeds the engine's validity).
3. **GAP-5 Щаблі** (derives from the engine; unblocks governance transfer).
4. **GAP-4 Порука** (hangs off the engine).
5. **GAP-6 kernel boundary** (can run in parallel — licensing, not trust-logic; but
   must be settled before the engine is publicly committed).

Each node: scenarios → one-question-at-a-time resolution → invariant check (via the
constitution + trust invariants) → domain spec. Slowly. Run each proposed mechanism
through the constitution before it is written, exactly as the critic-lenses skill
prescribes.

---

## What this map is for
A navigator for the hardening phase. Before building any trust machinery, consult
this map: is the aspect declared-only or mechanised? how load-bearing? how
irreversible? Work the load-bearing wall first, one node at a time, checked against
the constitution. Update this map as each gap moves from NONE → mechanism defined.
