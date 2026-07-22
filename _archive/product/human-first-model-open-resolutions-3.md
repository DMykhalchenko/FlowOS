# Human-First Model — Open Question Resolutions (cont. 3)

Trace ID: TRC-HUMAN-FIRST-REQ-001-R3
Extends: human-first-model-requirements.md + resolutions logs 1 & 2 (append-only).
Related ground truth: product-constitution.md, mission.md, trust-economy.md
(esp. invariant 2 — shared act required; invariant 3 — system has no subjectivity).

---

## RESOLVED — OPEN-5 (part): Event occurrence & the trust-signal act

### The mechanism: a separate, optional, single-question act ("the scales")

After an event (or a non-event / cancellation), the trust signal is captured as a
**separate explicit act**, offered to each participant:

- **One question:** "change trust — and which way?" — a **weighted** choice
  (up / neutral / down, i.e. scales/ваги), not a bare yes/no.
- **Optional:** the participant **may answer or ignore it.** Ignoring = no act = no
  trust change (consistent with "no reaction → no trust change"). Answering is never
  required to "close" the event — obligation to judge would be coercion; trust is
  voluntary.
- **Offered only to participants** of the event (direct participants only — no
  third parties, no hearsay).

### Why this is the clean solution (constitutional fit)
- **System has no subjectivity (inv. 3):** the system only *asks the question*. The
  decision to move trust, and by how much, is the **human's act**. The human emits
  the delta, never the system.
- **Shared act required (inv. 2):** the question is posed only to direct
  participants of the event; only a participant can move the scales.
- **One unified mechanism** for all cases — event happened, event didn't happen
  (no-show), commitment cancelled: in every case the same optional single-question
  weighted act is offered to the affected participant(s). No separate no-show
  auto-penalty, no separate cancellation rule — always a human moving the scales.
- **Weighted = the Довіра metric (R5.7):** the act is not binary ±; it is a weighted
  signal from a human. The weight is the measurable trust delta the owner asked for.

### What the system records vs. what the human does
- **System records facts:** commitment made, cancellation (+reason), event
  occurrence signals, who participated, timestamps — immutable ledger facts, NOT
  trust deltas.
- **System asks:** offers the optional single-question weighted act to participants.
- **System warns:** informs users that commitment / cancellation / the post-event
  act may change trust — informational only.
- **Human acts:** moves the scales (up/neutral/down) or ignores. Only this emits a
  Довіра delta.

### Open within OPEN-5 (still to discuss)
- **Scale symmetry & magnitude:** is the weighted scale symmetric (equal up/down
  range)? bounded? does context (early cancel vs last-minute) affect available
  weight, or is weight purely the human's free choice? (Next.)
- **Event-occurrence fact:** how the "did it happen" fact is recorded that *precedes*
  the trust act — who signals occurrence (each confirms own participation / leader
  marks / mutual). The trust act is settled; the occurrence-fact recording is not yet.
- **Host-less event variant** (R5.5 / OPEN-4).
- Whether the full Намір→Commitment→Occurrence→Trust-act schema lives here or in a
  dedicated domain spec touching trust-economy (likely dedicated, given invariant weight).

---

## (further resolutions appended below as decided)
