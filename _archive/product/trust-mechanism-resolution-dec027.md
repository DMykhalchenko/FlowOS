# Trust Mechanism — Resolution: DEC-027 (weight governance, variant Б)

Trace ID: TRC-TRUST-MECH-RES-008
Status: Resolves DEC-027 at the MECHANISM level. Unblocks trust-delta implementation.
Extends trust-mechanism-spec.md (TRC-TRUST-MECH-SPEC-001). Append-only.
ACTION REQUIRED: DEC-027 must be created as a real entry in docs/domain/decision-log.md
— it was referenced everywhere (spec, gap-map) but the entry itself did not exist
(dangling trace). This log records the decision; Claude Code authors the decision-log entry.
Checked against: constitution (community-governed weights), trust-economy invariants,
and the trust ≠ mastery resolution (RES-007).

---

## The chicken-and-egg that reframes DEC-027

Weights (base deltas, multipliers M, thresholds) are **community-governed** (per the
spec / constitution). But on pre-MVP **no community exists yet.** So:
- Weights must be set by the community (constitutional).
- No community exists.
- ⇒ "Make DEC-027 Decided" cannot mean "here are the weight values" — that would be the
  founder unilaterally setting what must be community-governed.

**Reframing:** "Decided" for DEC-027 means **the mechanism of weight governance is
decided**, NOT the values. Values remain configuration the community fills later.

## Decision — variant Б: neutral weights until community; multipliers activate with community

- **Until a community exists, all weights are neutral (M = 1.0).** Every act of kept
  constancy weighs equally. Multipliers (altruism ×M>1, costly altruism ×M≫1, deception
  ×negative) are **switched off** — they wait for a community to govern them.
- **Multipliers activate only when there is a community** to govern them. The most
  subjective part of the model (interpreting an act's context → a multiplier) is
  deferred to the body constitutionally entitled to decide it.

### Why Б (the two rejected)
| Option | Verdict |
|---|---|
| (А) Founder bootstrap weights, marked temporary | Rejected as default — founder unilaterally sets contested values (multipliers), violating "community-governed" even if marked temporary. |
| (В) Block trust-deltas entirely until community | Rejected — self-blocking: trust is needed to grow the community that would govern trust. Worst chicken-and-egg. |
| **(Б) Neutral 1.0 until community; multipliers activate with community** | **Accepted** — does not violate "community-governed" (1.0 is not a contested value, it is the *absence* of judgment); unblocks the ledger now; defers the subjective multipliers to the community. |

## Why Б is constitutionally clean (not just pragmatic)
- Neutral weight (1.0) is **not a contested value** — it is the absence of a judgment.
  Setting everything to 1.0 is not the founder deciding *whose act matters more*; it is
  the founder declining to decide, leaving that to the community. So "community-governed"
  is not violated.
- This maps onto the trust ≠ mastery clarification (RES-007): neutral weights = **trust
  as pure constancy** (kept word / broke word, no amplification). Multipliers (altruism,
  deception) are **interpretation** of an act's meaning — a value judgment — which is
  exactly what should wait for the community. Constancy is recordable now; interpretation
  waits.

## What this unblocks
- The trust-delta engine can be **implemented now** with neutral weights: act → ledger →
  derived balance works, Δ = base_delta × 1.0. The mechanism runs; the ledger
  accumulates real constancy.
- When a community exists (post governance bootstrap), multipliers are switched on under
  community governance, applying **forward only** (immutable ledger never re-priced —
  per the spec). Pre-community acts keep their neutral weighting; they are not
  retroactively re-multiplied.

## Forward-only confirmation
Activating multipliers later is a **forward-only** weight change (consistent with the
spec's rule that the immutable ledger is never re-priced retroactively). Acts recorded
in the neutral phase stay neutral; multipliers apply to acts after activation.

## Net
- DEC-027 = **Decided at mechanism level**: neutral 1.0 weights until a community exists;
  multipliers activate under community governance, forward-only.
- Trust-delta implementation is **unblocked** (was blocked while DEC-027 was Proposed).
- **ACTION:** create the real DEC-027 entry in decision-log.md (status Decided, this
  mechanism) — closes the dangling-trace issue flagged in the gap-map. (Claude Code.)
- Remaining: governance transfer (deferred, post Open Core); Open Core cleanup
  (§3–5 vs §16, Щаблі ref, duplicate doc); act-taxonomy authoring (Epic #452).
