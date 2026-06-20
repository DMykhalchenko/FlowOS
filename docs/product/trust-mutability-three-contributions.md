# Trust mutability — three contributions (Умови · Знання · Допитливість)

Trace ID: TRC-TRUST-3CONTRIB-001
Status: CONFIRMED v3 (owner 2026-06-19). Canonical. Supersedes earlier v1/v2 drafts. Defines when trust
on an event becomes mutable. Related: trust-economy.md, trust-mechanism-spec.md, light model, Nash /
mechanism-design (collusion is NOT prevented by Nash alone — this model addresses it),
product-constitution Art. II (system has no agency).

---

## The rule

Trust on an event becomes **mutable only when all THREE CONTRIBUTIONS are present**, each named by its
NATURE:

1. **Умови / Conditions — the host** (creates the space / environment).
2. **Знання / Knowledge — the teacher** (carries mastery, leads).
3. **Допитливість / Curiosity — the student.** Canonical Ukrainian term = **допитливість**
   (inquisitiveness / "пытливость ума", active seeking-to-root) — NOT passive цікавість/interest, NOT
   mere attendance. EN gloss "Curiosity" for readability. Допитливість is the nature of the student.

## Contributions, not headcount

The condition is on CONTRIBUTIONS (natures), not on the number of people. One actor may carry TWO
natures (a teacher who is also their own host = Умови + Знання). The THIRD nature (Допитливість) MUST
come from an INDEPENDENT actor.
- separate host + teacher + student = 3 actors, 3 contributions;
- teacher-as-own-host + student = 2 actors, 3 contributions.

## Below three → trust frozen, mastery still accrues

If fewer than three contributions are present, the event still happens and MASTERY still accrues
(+1 base, unconditional), but TRUST is FROZEN. Each contribution = an act of intent (Намір), active.
The system records PRESENCE via the role committed; it NEVER measures the magnitude or quality of a
contribution (no "is the student curious enough" gate — impossible and unconstitutional; no judging
inner state).

## Exposure scales with natures carried

The amount of trust at stake through an actor is a function of the number of role-natures they carry.
More natures = more exposure both ways (a teacher-host is more exposed). Linear-by-role-count is the
simplest honest default (confirm at implementation).

## Anti-collusion
A dual-role actor cannot move trust with a captive partner — an independent third nature is required.
This is the mechanism-design guarantee Nash framing alone does not give.

## Composition with the light model
Mastery base is unaffected (always +1). Trust-light flows only when all three contributions are
present; the bonus goes to the recipient's aura aggregate; trust on one's own card is not shown.

## CODE / IMPLEMENTATION FLAGS
1. 3-contribution eligibility gate — count distinct contribution NATURES, not actors. Extend / sit
   beside TrustEdgeEligibilityRaised.
2. NO measurement of quality — presence only.
3. Independence of the third — encode "at least one independent contributor".
4. Exposure weighting — linear by role-count (simplest honest default); confirm.
5. Mastery +1 emitted regardless of the gate.

## Status
Confirmed v3, canonical. v1/v2 superseded (delete the stale Drive copies + `.gdoc` stubs:
`trust-mutability-three-contributions.md.gdoc`, `…-v2.md.gdoc`).
