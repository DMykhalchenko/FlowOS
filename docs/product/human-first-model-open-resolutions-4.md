# Human-First Model — Open Question Resolutions (cont. 4)

Trace ID: TRC-HUMAN-FIRST-REQ-001-R4
Extends: resolutions logs 1–3 (append-only).
Related ground truth: trust-economy.md (TRC-TRUST-ECONOMY-001) — **the weight model
already exists there; this log only reconciles our Commitment mechanism with it.**

---

## RESOLVED — OPEN-5 (weights): the model ALREADY EXISTS in trust-economy

The "scale symmetry / weight magnitude" question raised during discussion is NOT an
open question — trust-economy.md already defines the full weight model. Our
Commitment mechanism is an *application* of it, not a new model. Reconciliation:

### What trust-economy already fixes (do not re-invent)
- **Additive factor:** every act has a base delta by type/outcome; more acts →
  linearly more Довіра.
- **Multiplicative factor (context):**
  - Act with financial component (fee confirmed) → **×1.0 (base)**.
  - Act without financial component (fee = 0) → **×M > 1.0**.
  - Act at personal cost (altruism, emergency cover, waived fee) → **×M >> 1.0**.
  - **Intentional deception** (declared altruism, participants signal otherwise) →
    **negative multiplier**.
- **Evaluation is the participants' exclusive prerogative** — not the system. (This
  is exactly our variant-А conclusion: humans judge, system records + asks.)
- **Weight values (M, base deltas, thresholds) are community-governed** (DEC-027),
  versioned, public — NOT platform-set, NOT a free per-act magnitude.
- **Natural asymmetry** comes from invariant 5 (Довіра ≥ 0): down is floored at
  zero, up is not — asymmetry is constitutional, not invented.

### Therefore the earlier "weight symmetry" sub-question is CLOSED
Weight is neither "free human magnitude" nor a system-imposed scale: it is the
**base delta (by act type) × context multiplier (financial / altruistic / costly /
deceptive)**, with values community-governed. The human's post-event act *signals*
(moves direction / confirms context); it does not invent an arbitrary magnitude.
Owner's phrasing confirms this exactly: routine/financial acts = fixed unit (×1.0);
altruism multiplies (×M>1).

### What our Commitment mechanism ADDS (genuinely new, needs authoring)
Our Намір → **Коммітмент** → occurrence → optional single-question weighted act is a
new **act type** to slot into the existing taxonomy (taxonomy itself is "to be
authored", Epic #452). Specifically:
1. **Commitment made** → recorded as an immutable **fact** (not a delta).
2. **Commitment cancelled (+reason)** → recorded as a **fact**; surfaced to the
   other party.
3. **Occurrence / non-occurrence** → recorded as **fact(s)** from participant signals.
4. **Post-event optional weighted act** (our "scales" question) → this is a
   **participant signal** that feeds the EXISTING multiplier model:
   - the act's base delta + context multiplier (financial vs altruistic) already
     defined by trust-economy;
   - the participant's optional signal supplies direction/judgment;
   - deception (declared vs signalled mismatch) routes into the existing negative
     multiplier.
   So our "weighted scales" = the participant-evaluation half of trust-economy's
   multiplier model, applied at event close. Not a new weighting scheme.

### Constitutional fit (re-confirmed against the source)
- Acts only ✓ · Shared act ✓ (signal only by participants) · System no subjectivity
  ✓ (records facts, asks, warns; humans judge & supply context) · Immutable ledger ✓
  (commitment/cancellation/occurrence as facts) · Non-negative ✓ (down floored at 0).

---

## Net: OPEN-5 is essentially resolved at the model level
- Two-stage Намір→Коммітмент: ✓ (R2 log)
- Cancellation with reason, other party decides: ✓ (R2 log)
- Only humans emit deltas; system records + asks + warns (variant А): ✓ (R2 log)
- Occurrence captured via optional single-question weighted participant act: ✓ (R3 log)
- Weight model (additive + multiplier, community-governed): ✓ ALREADY in trust-economy
- **Remaining to author (not decide):** slot the Commitment act-type into the act
  taxonomy + delta/multiplier table — this is Epic #452 domain-blueprint work, and
  it is *authoring against a settled model*, not an open design question.

## Still genuinely open (other OPENs, not OPEN-5)
- OPEN-2 (Practitioner→Host requirement fields)
- OPEN-3 (Blog vs Content Hub — one system)
- OPEN-4 (host-less event variant — note: trust-economy's model already supports it;
  just needs the act-type defined, same as above)
- OPEN-6 (vision.md term-shift addendum via governance)
- Whether the Намір/Commitment/event schema is authored as its own domain spec
  (recommended — it touches the act taxonomy and Epic #452).
