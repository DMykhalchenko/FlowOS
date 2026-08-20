# Intent → Commitment → Occurrence → Trust-Signal Act — Domain Specification

Trace ID: TRC-INTENT-EVENT-001
Status: Model settled. Act-type taxonomy authoring still genuinely pending (verified
2026-08-19: no act-type enum exists in code yet; matches gap-map GAP-1 — TrustLedger
implementation has not started). The routing pointer is stale: Epic #452 is CLOSED
(2026-06-05); this authoring work needs a live tracking issue, not that epic.
Related:
- trust-economy.md (TRC-TRUST-ECONOMY-001) — acts, Довіра, weight model, invariants (source of truth)
- human-first-model-spec.md (TRC-HUMAN-FIRST-SPEC-001) — §HF-4 (source of this spec)
- product-constitution.md (TRC-CONSTITUTION-001) — invariants #2, #3

Purpose: define the Namір → Commitment → Occurrence → Trust-signal act sequence as new
act-types to slot into the existing trust-economy act taxonomy. This is **authoring work
against a settled model** — the weight model and constitutional invariants are unchanged.

---

## Context

`trust-economy.md` states: "The complete act taxonomy and their delta weights are defined
in the domain blueprint — authoring still pending. Epic #452, the former routing vehicle, is
CLOSED (2026-06-05); this work needs a live tracking issue instead."

This document authors the **Commitment / Occurrence / Trust-signal** portion of that taxonomy.
It does not change any trust-economy invariant; it only specifies how these act-types fit
into the existing framework (additive base delta + context multiplier, community-governed weights).

---

## Invariant pre-check

All act-types defined here must satisfy trust-economy constitutional invariants.
Verified:

| Invariant | Check |
|---|---|
| #1 — Acts only | ✅ Commitment, Cancellation, Occurrence, Trust-signal are all explicit human acts. |
| #2 — Shared act required | ✅ Trust-signal act is offered only to direct participants of the event. |
| #3 — System has no subjectivity | ✅ System records facts and asks a question. Only humans move the scales. |
| #4 — Non-convertibility | ✅ None of these act-types create convertible value. |
| #5 — Non-negative | ✅ Negative deltas floored at zero; trust-signal down-signal cannot go below 0. |
| #6 — Immutable ledger | ✅ Commitment, Cancellation, Occurrence recorded as immutable facts. |
| #7 — Privacy by default | ✅ Individual signals are not exposed; aggregated only. |

---

## Stage 1 — Intent (Намір)

**Covered by existing trust-economy §Намір — The First Act.**
Intent is already defined in trust-economy.md as the first act that makes an actor
discoverable. No new act-type needed here — the existing Намір definition covers the
intent-declaration act.

Additions to the existing definition:

- A Practitioner may declare **directional Intent** (Намір): "I will run a session at
  time T, in a place of type P, for approximately N students."
- A Studio may declare **space Intent**: "I have a slot at time T; I need a Practitioner
  for discipline D."
- These declarations are **light-stage** — no obligation, no trust delta yet. Backing out
  of an unmatched Intent is neutral.
- Intent declarations are **visible** to relevant other facets (Studio Intents visible to
  Practitioners; Practitioner Intents visible to Studios and Students).

---

## Stage 2 — Commitment

### Definition
A Commitment is an explicit, conscious act by which a person accepts an obligation:
- Student books a session → Student makes a Commitment.
- Practitioner confirms they will run a session → Practitioner makes a Commitment.
- Studio confirms their space for a session → Studio makes a Commitment.

### What the system does
- Records the Commitment as an **immutable fact** (not a Довіра delta).
- **Warns** all committed parties: "This commitment may affect your Довіра if broken."
  Warning is informational; it does not itself move Довіра.

### Commitment cancellation
- Any committed party may cancel, but must state a **reason**.
- The other party receives the cancellation + reason and **decides** how to treat it
  (their evaluation is itself an optional act — see Stage 4).
- Cancellation is a fact recorded on the immutable ledger: who cancelled, when, why.
- System **does not auto-adjudicate**: no automatic trust penalty for cancellation.
- System surfaces the cancellation+reason to the affected participant so **they** may act.

### Act-type entries for the taxonomy table

| Act | Actor | Fact recorded | Trust delta |
|---|---|---|---|
| `CommitmentMade` | Student / Practitioner / Studio | Commitment: parties, session, timestamp | None — immutable fact only |
| `CommitmentCancelled` | Student / Practitioner / Studio | Cancellation: actor, reason, timestamp | None — trust delta from Stage 4 act only |

---

## Stage 3 — Occurrence

### Definition
After the scheduled time passes, **occurrence facts** are recorded. These are facts, not
trust deltas. They establish whether a session happened and who participated.

### Recording mechanism
Occurrence is recorded via participant signals:
- Each participant (Student, Practitioner) signals their own participation.
- Or: the session leader (Practitioner) marks completion and participant presence.
  (The exact mechanism — mutual confirmation vs. leader-marks — is an implementation choice
  for Epic #452; both are valid; the model supports either.)

### Host-less event variant
If no Studio participates in the session:
- No Studio occurrence signal.
- No Studio trust-signal act offered (no Studio party present).
- Everything else (Occurrence recording, Student/Practitioner trust-signal act) works identically.

### Act-type entries for the taxonomy table

| Act | Actor | Fact recorded | Trust delta |
|---|---|---|---|
| `OccurrenceConfirmed` | Practitioner / Student | Session happened; participants list | None — fact only |
| `OccurrenceSignalled_NoShow` | Practitioner or Student | Absence recorded for named party | None — trust delta from Stage 4 act only |

---

## Stage 4 — Optional trust-signal act ("the scales")

### Definition
After occurrence (or non-occurrence / cancellation), the system offers each participant
an optional, single-question, weighted act:

> "Did this interaction affect your trust in the other party — and which way?"
> **Up / Neutral / Down**

This is the **exclusive mechanism** by which any of these event types produces a Довіра delta.

### Properties
- **Optional.** Ignoring = no act = no trust change. A participant is never required to signal.
- **Offered only to direct participants** of the event. No third parties. No hearsay.
- **One question, weighted choice** — not a numeric slider; a direction signal. The weight
  (delta magnitude) is determined by the act-type and context multiplier, not by the human.
- **Timing:** offered after occurrence is recorded, or after a cancellation+reason is received.

### Integration with the existing trust-economy weight model

The trust-signal act is an application of the existing model — not a new weighting scheme:

| Context | Multiplier (from trust-economy.md) | Verification |
|---|---|---|
| Act with financial component | ×1.0 (base) | System-derived from payment record |
| Act without financial component | ×M > 1.0 | System-derived + participant signal |
| Act at personal cost | ×M >> 1.0 | System-derived cost evidence + participant signal |
| Declared deception (mismatch) | Negative multiplier | Participant signals diverge from declared context |

The participant's direction signal (up/neutral/down) supplies the judgment. The weight
magnitude comes from the act-type base delta × context multiplier. The human does not
set an arbitrary magnitude.

Weight values (M, base deltas) are community-governed (DEC-027) — not set by the platform.

### Act-type entries for the taxonomy table

| Act | Actor | Signal | Trust delta |
|---|---|---|---|
| `TrustSignal_Up` | Student / Practitioner / Studio | Positive, for the other party | +base delta × context multiplier |
| `TrustSignal_Neutral` | Student / Practitioner / Studio | Neutral (no change intended) | None |
| `TrustSignal_Down` | Student / Practitioner / Studio | Negative, for the other party | −base delta × context multiplier (floored at 0) |

---

## Summary — new act-types to add to trust-economy taxonomy

| Act-type | Stage | Delta | Notes |
|---|---|---|---|
| `CommitmentMade` | 2 | None | Fact only |
| `CommitmentCancelled` | 2 | None | Fact + reason; surfaces to other party |
| `OccurrenceConfirmed` | 3 | None | Fact: session happened, who participated |
| `OccurrenceSignalled_NoShow` | 3 | None | Fact: no-show by named participant |
| `TrustSignal_Up` | 4 | + (additive + multiplier) | Optional; participants only |
| `TrustSignal_Neutral` | 4 | None | Optional; no-op signal |
| `TrustSignal_Down` | 4 | − (floored 0) | Optional; participants only |

These supplement — do not replace — the existing act examples in trust-economy.md §Act examples.

---

## Implementation notes (Epic #452)

- Each stage produces domain events: `CommitmentMade`, `CommitmentCancelledWithReason`,
  `SessionOccurrenceRecorded`, `TrustSignalEmitted`.
- Trust-signal acts feed the `TrustLedger` aggregate in the Practitioner bounded context
  (and equivalent for Studio and Student, per trust-economy.md §Relationship to Gamification).
- The "ask the question" UI is a separate, non-blocking flow: participant may dismiss;
  the offer may expire after N days (platform-configured, community-governed).
- Host-less event: the Commitment, Occurrence, and Trust-signal flows are identical; the
  Studio party is simply absent (no Studio commitment, no Studio occurrence, no Studio
  trust-signal offered).
