# Trust Mechanism — Resolution: No duration tracking (closes Test 4 A/B)

Trace ID: TRC-TRUST-MECH-RES-003
Extends: trust-mechanism-edge-cases-2.md (TRC-TRUST-MECH-EDGE-002), append-only.
Checked against trust-economy invariant 3 (system has no subjectivity).

---

## RESOLVED — Test 4 (late / early-leave): variant A — NO duration tracking

**Decision (owner):** No tracking by duration. If a person needs to arrive or leave
while the session is still ongoing, that is **a matter between the person and the
teacher** — not the system's.

Concretely:
- The system does **NOT** record arrival/departure times, does NOT compute
  "present X of Y minutes," has no concept of "partial presence" as a measured value.
- Presence remains **binary at the fact level**: the person was part of the act, or
  was not. If they were physically there (even partly), the presence-key assembled →
  the act occurred → they are eligible for the optional post-act trust signal.
- **Partiality lives only in human judgment.** The teacher (a living witness who saw
  the person arrive late or leave early) may reflect it in their own optional weighted
  trust act — or not. The student may reflect a justified late arrival in theirs. The
  system neither knows nor scores it.

## Why this is right (all axes converge on A)

- **Constitution (inv. 3):** the system never touches duration → nothing can become a
  covert metric/verdict. Strictly clean. (Variant B's recorded time carried a drift
  risk toward being perceived as evaluation; A removes the risk entirely.)
- **Context (trust burned by surveillance):** for an audience worn down by being
  tracked and monitored, a system logging when you came and left reads as
  surveillance, not help. A says: "we don't track your minutes; we trust people to
  sort it out." Congruent with the product; B would dissonate.
- **Implementability:** A is simpler — no time fields, no check-out UI, no "who marks
  the leave" problem (an early-leaver is never reliably logged anyway). B adds
  complexity that also works unreliably.
- **No real loss:** the teacher already KNOWS the student left early (they were there,
  they saw it). They don't need a system record to weigh it in their signal. The
  living witness's memory suffices; B would only duplicate — by surveillance — what the
  human already knows.

## Net rule
**No duration-based tracking or scoring, ever.** Arrival/departure during a live
session is a human matter (person ↔ teacher). The system records only that the act
occurred (presence-key assembled); all nuance of partial participation is carried by
the participants' optional human signals, never by a system measurement.

This sits alongside the prior bans (no decay, no auto no-show penalty, no TrustRank):
all are the same principle — the system records facts, humans move trust.

## Open items updated
- Test 4 A/B → **CLOSED (A).** Remove any "partial fulfilment as recorded fact" from
  authoring consideration; partial fulfilment is just full-occurrence + optional human
  signal. (Simplifies act taxonomy, Epic #452.)
- Still open from prior logs: K3 (mutual-confirmation direction set; literal crypto
  open), K5 (group), act-role rule, walk-in/empty-Намір sub-case, Щаблі (GAP-5),
  Порука (GAP-4), kernel boundary (GAP-6), DEC-027 Proposed→Decided.
