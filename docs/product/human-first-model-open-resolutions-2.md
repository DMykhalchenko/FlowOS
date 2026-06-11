# Human-First Model — Open Question Resolutions (cont. 2)

Trace ID: TRC-HUMAN-FIRST-REQ-001-R2
Extends: human-first-model-requirements.md + ...-open-resolutions.md (append-only).
Related ground truth: product-constitution.md, mission.md, trust-economy.md
(esp. invariant 3 — system has no subjectivity).

---

## RESOLVED — OPEN-5 (part): Intent → Commitment → Act → Довіра mechanics

### Two-stage model (variant В) with explicit Commitment

The trust-bearing structure has two stages:

1. **Intent (Намір) match — light stage.** A practitioner/host declares an Intent;
   others see it and express counter-Intent. Matching Intents are a *plan*, not yet
   a binding obligation. Backing out here is light/neutral (especially if early).

2. **Commitment (Коммітмент) — full stage.** An explicit, conscious step where a
   person *takes on* the obligation: a seeker books a practice; a practitioner
   confirms they will run it; a host confirms the space. Commitment = accepted
   obligation, not a plan. This is the full trust-bearing stage.

### Commitment cancellation
- A committed party **may cancel**, but **with conditions**: they must **state a
  reason**.
- The **other party then decides** how to treat it (e.g. a seeker cancels with a
  reason → the practitioner decides whether it was legitimate).
- Cancellation is therefore a **request evaluated by a human**, never an automatic
  verdict.

### Who emits a trust change — RESOLVED: variant А only
**Only humans change trust. The system never judges.**
- A commitment or its cancellation is, by itself, **neutral** to Довіра.
- A Довіра change occurs **only when a human participant acts** — i.e. the affected
  party (practitioner/host/seeker) actively signals, as their own act, that they
  were let down (or, positively, that the other showed up / delivered).
- No reaction → no trust change. The system does **not** auto-emit a "broken
  commitment" penalty.
- This is strict constitutional compliance: trust-economy invariant 3 — *the system
  has no subjectivity; no automated process may emit a trust delta as its own act.*
  Trust is moved by the human participant, not the platform.

### What the system DOES do
- **Records facts** (commitment made, cancellation made, with reason, with
  timestamps) as immutable ledger entries — these are facts, not trust deltas.
- **Warns / notifies**: the system explicitly informs users that a commitment, and
  its cancellation, are **actions that *may* lead to trust changes** — so people act
  knowing the stake. The warning is informational; it never itself moves Довіра.
- Surfaces the cancellation + reason to the other party so *they* can act.

### Constitutional check
- Acts only ✓ (trust moves via a human's act, not a job).
- Shared act ✓ (only a participant in the commitment can signal about it).
- System has no subjectivity ✓ (system records + warns; humans judge).
- Immutable ledger ✓ (commitment/cancellation recorded as facts).
- Privacy ✓ (detail visible per privacy rules; aggregate signals only public).

### Still OPEN within OPEN-5
- **Event-occurrence definition** (R5.7): what counts as the event having happened,
  who participated, completion vs no-show — the act schema. (Next to discuss.)
- **Host-less event variant** (R5.5 / OPEN-4).
- Whether this whole Намір→Commitment→Act schema is detailed here or spun into its
  own domain spec touching trust-economy (likely the latter, given invariant weight).

---

## (further resolutions appended below as decided)
