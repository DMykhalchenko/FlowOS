# Trust Mechanism — Edge-Case Test: Late / Early-Leave (partial participation)

Trace ID: TRC-TRUST-MECH-EDGE-002
Extends: trust-mechanism-edge-cases.md (TRC-TRUST-MECH-EDGE-001), append-only.
Checked against trust-economy invariant 3 (system has no subjectivity) and the
Намір→Коммітмент model.

---

## Test 4 — Student arrives late / leaves mid-session (partial participation)

**Against current model:** the presence-key is **binary** (present / absent). Late
arrival and early departure introduce a **third state: partial presence** — the person
was there, but not for the whole act. A binary key cannot represent this: it would say
"present" (wrong) or "absent" (also wrong).

### The trap (must NOT take it)
Making the system **measure** duration — check-in/check-out timestamps, "was there 40 of
60 minutes," compute a partial-act score. This **violates invariant 3**: the system would
be *evaluating* the act (how much is enough?), judging "partial presence = partial act."
Who decides 40/60 is a "lesser act"? If the system does, it judges. Same back-door as
decay and auto-penalty for no-show, both already rejected. **Measuring duration =
system-as-judge.**

### The clean resolution (constitutional)
Late/leave are **facts that are recorded but NOT evaluated by the system.**
- The presence-key still assembled (the person was physically part of the act) → **the
  act occurred**, and everyone who was there is eligible for the post-act optional
  trust signal.
- **Partiality is context for HUMAN judgment, not a metric for system judgment:**
  - The teacher whose session the student left mid-way MAY reflect that in their own
    optional weighted signal — or may not (perhaps the student had a good reason the
    teacher knows).
  - A student who was late through no fault (host opened late) may reflect that in
    their own signal.
- The system records the fact; participants express the value. Same split as no-show.

### Where it genuinely touches trust-economy (the real question)
Late/leave create an **asymmetry of obligation** absent from the binary model. Recall
Намір→Коммітмент: the student committed to the *session* (whole) but fulfilled it
*partially*. This is neither no-show (full non-fulfilment) nor full fulfilment — it is
**partial fulfilment of a commitment.**

**Decision needed (affects the act taxonomy):** is partial fulfilment its own fact-type,
or just full-occurrence + an optional negative signal from a dissatisfied participant?

- **(A) Minimal:** no special "partial" state. The act occurred (physically present),
  full stop. If the teacher dislikes the early leave, they lower trust via their
  optional act. The system has no word for "partial." Clean, simple, zero system
  judgment.
- **(B) Record partiality as a fact:** the contract records "student present 10:15–10:40
  of 10:00–11:00" as an **objective fact** (not an evaluation), visible to participants,
  who decide what to do with it. System records time, human still judges.

**Trade-off:**
- (A) is **cleaner constitutionally** — the system never touches duration, zero risk of
  becoming a judge. Nuance lives only in the human signal.
- (B) gives people **more context** for an honest signal (the teacher sees "left after
  40 min" and judges informed, not from memory). **Risk:** recorded time *feels* like a
  metric and may slowly be perceived as an evaluation even if formally a fact — a
  slippery slope toward invariant 3.

**Owner to decide A or B.** Leaning note (not a push): (A) is safest against invariant 3;
(B) is more useful but must hold a hard line that recorded time is a fact, never a
system-computed score, and never auto-affects Довіра.

### Combination case: late walk-in
Late + unbooked (Test 1 + Test 4): Намір empty, commitment collapsed into presence, and
presence is partial. The model must survive it: Host records "walk-in, arrived 10:15,"
the act occurred for them from entry onward, then the normal optional signal. Edge but
must not break.

## Open items updated
- **NEW decision A/B (partial fulfilment):** is partiality a recorded fact (B) or only
  carried in the human signal (A)? → affects act taxonomy (Epic #452). Owner to decide.
- Reinforces the prior rule: the system records facts (occurrence, and possibly
  time-in/out if B), participants alone move trust. No duration-based scoring, ever.
- Partial fulfilment joins no-show and full-fulfilment as commitment outcomes — all
  resolved by optional human signal, none by system verdict.
