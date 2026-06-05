# Trust Economy — «Довіра»

## Purpose

Define the platform-level internal currency "Довіра" (Trust), its formation mechanics,
visibility model, delegation rules, privacy constraints, and relationship to the
gamification and monetisation layers.

This document is the single source of truth for the Trust concept.
Do not confuse it with tenant-scoped internal credits (see `domain/policies.md §11`).

---

## Core Concept

**Довіра** is the symbolic name for the platform's reputation currency.

It is not a commercial instrument. It cannot be exchanged for money, used to pay
for services, or transferred between actors. It is a signal of accumulated trust —
a practitioner's track record, a studio's reliability, a student's commitment.

Довіра is **platform-scoped**: it belongs to the actor on the platform, not to any
single tenant/studio. A practitioner's Довіра balance follows them across every
studio they collaborate with.

### Constitutional invariants

These rules are platform-level and cannot be overridden by any tenant configuration,
admin action, or future commercial decision:

1. **Acts only.** Довіра changes exclusively as a consequence of a public act.
   No background jobs, no time-based decay, no administrative correction.
2. **Shared act required.** A reputation signal is valid only if the signalling actor
   was a direct participant in the act that produced it. An actor cannot affect
   another actor's Довіра through an act they were not directly connected to.
   There are no third-party reputation signals. No hearsay.
3. **Actors only — the system has no subjectivity.** A trust-affecting act requires a
   human actor (Practitioner, Studio, or Student). Changing reputation is itself a
   kind of act; an act requires a subject. The platform infrastructure records facts
   and derives balances — it does not judge. No automated process, background job, or
   scoring algorithm may emit a trust delta as its own act. Automated processes may
   record that an act occurred, but the resulting trust delta flows from the
   participation of the human actors in that act, not from the system's evaluation of it.
4. **Non-convertibility.** Довіра cannot be bought, sold, gifted, or converted into
   any currency — internal or external. Paying for a plan does not grant Довіра.
5. **Non-negative.** Довіра ≥ 0 at all times. Negative deltas that would push the
   balance below zero are absorbed; the balance stays at zero.
6. **Immutable ledger.** Every trust-affecting act is recorded as an immutable entry.
   The balance is always derived from the ledger, never stored as a mutable field.
7. **Privacy by default.** An actor's detailed act history is visible only to
   themselves. Public signals are aggregated and indirect.

### What Довіра is not

| Concept | Distinction |
|---|---|
| Tenant internal credits (`domain/policies.md §11`) | Commercial, studio-issued, tenant-scoped, redeemable for services |
| Gamification points (`domains/gamification.md`) | Tenant-configured, engagement-driven, per-programme |
| Tenant-level Порука (see below) | Studio/practitioner endorsement within a single tenant |
| Payment / Invoice | Financial instrument with external settlement |

---

## Actors and Direction

Довіра flows in three directions simultaneously. Each actor type has its own
Довіра ledger; the signal is not shared across types.

| Actor | Earns Довіра from | Motivator |
|---|---|---|
| **Practitioner** | Students (attendance, reviews, retention) and Studios (collaboration quality) | Attract students; access better studio partnerships |
| **Studio** | Practitioners (fill-rate, practitioner retention) and Students (review scores, rebooking) | Attract high-Довіра practitioners; justify paid tools |
| **Student** | Practitioners (attendance consistency, no-show rate) and Studios (loyalty, referral) | Priority access, perks, early-access features |

---

## The Public Act — Атомарна Одиниця

The atomic unit of the Trust economy is the **public act** — a verifiable,
observable, system-recorded action attributable to a specific actor.

An act must be:
- **Observable** — visible on the platform in some form (at minimum to the actor themselves)
- **Verifiable** — the system can confirm it happened (it is a domain event)
- **Attributable** — unambiguously linked to one or more actors

Every trust delta is produced by an act event. There are no other sources.

### Act examples

| Act | Actor | Trust direction |
|---|---|---|
| `SessionCompleted` | Practitioner | +Довіра from students |
| `BookingMadeOnTime` | Student | +Довіра from practitioner |
| `CancellationWithSufficientNotice` | Any | neutral or small positive |
| `LateCancellation` | Any | negative delta |
| `NoShowRecorded` | Student or Practitioner | negative delta |
| `ReviewLeftForSession` | Student | +Довіра for practitioner; +Довіра for student (act of giving feedback) |
| `StudioCollaborationActivated` | Studio + Practitioner | mutual +Довіра |
| `SchedulePublishedOnTime` | Studio | +Довіра from practitioners |
| `SubstitutionHandledWithNotice` | Studio | +Довіра from students |
| `PortfolioVerified` | Practitioner | +Довіра (platform-verified credential) |

The complete act taxonomy and their delta weights are defined in the domain blueprint
(to be authored as part of Epic #452).

---

## Act Weight Model — Additive and Multiplicative Factors

Not all acts are equal in trust weight. The model distinguishes two orthogonal
dimensions of an act's trust impact:

### Additive factor — the base delta

Every act produces a base trust delta determined by its type and outcome.
This is the additive layer: performing more acts accumulates more Довіра linearly.

### Multiplicative factor — the altruism signal

The context of an act can amplify its base delta through a multiplier.

The core insight: **an act performed without financial incentive is a stronger
signal of genuine intent than the same act performed for compensation.**
Sincere altruism is worth more than professional obligation — not because the
act is different, but because the motivation reveals something about the actor
that cannot be purchased.

| Act context | Multiplier direction | Examples |
|---|---|---|
| Act with financial component (paid session, booking fee present) | Base ×1.0 — no amplification | Paid class, booked session with fee |
| Act without financial component (free, community, charitable) | Base ×M where M > 1.0 | Free community class, pro-bono mentoring, charity event |
| Act that benefits an actor at personal cost (e.g. covering a session without pay at short notice) | Highest multiplier | Emergency substitution, waived cancellation fee for hardship |

The multiplier is **system-verifiable**: it is derived from objective facts in the
act record — whether a fee was charged, whether the session was marked as community
or charitable, whether the actor incurred a measurable cost. The system does not
infer intent; it reads the facts of the act.

### Design principle

This creates a flywheel of genuine contribution:

```
Commercial acts     → build Довіра linearly (×1.0)
Altruistic acts     → build Довіра faster   (×M > 1.0)
Costly altruism     → build Довіра fastest  (×M >> 1.0)
```

The result: actors who invest in community and help others without expectation of
return accumulate trust faster than those who only operate commercially.
This is intentional — the platform is designed to reward authentic contribution,
not transactional volume.

### Boundary conditions

- The multiplier applies only to acts that have already met the shared-act and
  actor-only invariants (constitutional invariants #2 and #3). The multiplier is
  an amplifier of a valid act, not a bypass of the invariants.
- Multiplier thresholds and exact M values are open design items (see DEC-024).
- A practitioner cannot self-declare altruism. The system derives the multiplier
  from verifiable act attributes, not from actor claims.

---

## Намір — The First Act

**Намір** (Intention) is the minimum public act required for an actor to become
visible on the platform. It is the zero-to-one moment.

- For a Practitioner: completing a public profile (name, discipline, at least one
  availability window, or a published public page).
- For a Studio: publishing a studio profile with at least one active schedule.
- For a Student: registering and making a first booking attempt (confirmed or waitlisted).

Until Намір is declared, the actor exists in the system but is not discoverable.
After Намір, the actor is visible in discovery results, ranked at the bottom of
their category by default.

Намір grants a small initial Довіра delta — enough to appear in results, not enough
to compete with actors who have earned trust through subsequent acts.

---

## Visibility and Ranking

All actors who have declared Намір are visible in public discovery. There is no
binary trust gate that hides low-trust actors; instead, Довіра continuously
influences ranking position.

```
Visibility = f(Намір declared)          — binary: yes/no
Rank       = f(Довіра balance, recency) — continuous signal
```

Low Довіра → visible but low-ranked.
No Намір → not visible.

---

## Lifting from Zero

An actor at zero Довіра (after negative acts have consumed all earned trust) is
not blocked — they remain visible but ranked at the floor. Recovery path:

1. Continue performing positive acts.
2. Accept tenant-level Порука (see below) as a temporary boost within a studio context.
3. Platform may offer structured "recovery challenges" (gamification layer) whose
   completion generates positive act events.

There is no administrative reset or shortcut. Recovery is earned.

---

## Tenant-Level Порука (Endorsement)

**Порука** is a trust delegation mechanism that operates at the **tenant level**,
not the platform level.

- A **studio** can grant a Порука credit to a practitioner it collaborates with.
  This gives the practitioner a visibility boost within that studio's context and
  signals to that studio's students that the studio endorses them.
- A **practitioner** can signal confidence in a studio (e.g., by actively promoting
  it to their student base or by accepting collaboration terms publicly).

Порука is **not** a transfer of platform Довіра. It is a tenant-scoped endorsement
signal that influences local discovery and ranking within the studio's context only.

If a practitioner endorsed by a studio behaves badly, that reflects negatively on
the studio's own platform Довіра via the act event model (studio endorsement of
a low-conduct practitioner = act attributable to the studio).

This creates genuine accountability: studios endorse carefully because their own
Довіра is at stake.

### What Порука is not

- It does not increase the practitioner's platform-level Довіра balance.
- It cannot substitute for earned acts on the platform.
- It is not a financial instrument.

---

## Privacy Model

**Principle: each actor sees their own acts. Public signals are aggregated only.**

| Signal | Visible to self | Visible to others |
|---|---|---|
| Full act ledger | Yes | No |
| Довіра balance (numeric) | Yes | No |
| Довіра tier label (new / established / trusted) | Yes | Yes (opt-in to display) |
| Aggregated public signal (e.g. "94% attendance rate") | Yes | Yes — no actor identity attached |
| Individual act by another actor | No | No |

No actor can see the individual acts or numeric balance of another actor.
Aggregated public signals (e.g., a practitioner's session completion rate) are
computed from the practitioner's own acts — not from student-attributed data.

Student acts that contribute to a practitioner's signal are counted but never
exposed as "student X did Y". The computation is one-directional and privacy-safe.

### GDPR and erasure

The immutable ledger principle and GDPR right to erasure are reconciled by
**anonymisation, not deletion**:

- When an actor requests erasure, their identity reference in the ledger is replaced
  with an anonymous identifier. The act record itself (type, timestamp, delta) remains.
- Aggregated signals derived from anonymised acts remain valid and are not recalculated.
- The actor's Довіра balance and tier label are deleted from public view immediately
  on erasure request.
- Acts that are co-attributed (e.g., a session involving both practitioner and student)
  are anonymised for the requesting party; the other party's record is unaffected.

This approach preserves ledger integrity and historical trust signals while satisfying
the right to erasure for personal identifiers. Legal basis: anonymised data falls
outside GDPR scope under Recital 26.

---

## Blockchain — Future Integrity Layer

The immutable ledger model is designed to be blockchain-compatible from day one.
An append-only, tamper-evident structure means a future migration to a
blockchain-backed ledger requires no domain model changes — only an infrastructure
swap of the storage layer.

No blockchain work is in scope before MVP. This is a post-MVP ADR decision.
The design constraint is: **do not build anything that would prevent the migration**.

---

## Relationship to Gamification

The gamification module (`domains/gamification.md`) is **tenant-scoped**: points,
badges, challenges, and leaderboards are configured per studio.

Довіра sits **above** the gamification layer at the platform level:

```
Platform layer:  Довіра ledger (platform-scoped, cross-studio, per actor)
                     ↑ fed by public act events
Tenant layer:    Gamification programme (points, badges, challenges, per tenant)
                     ↑ fed by domain events (attendance, booking, etc.)
```

Gamification outcomes can **generate** act events that feed Довіра
(e.g., completing a studio streak challenge = `AttendanceStreakMilestone` act),
but Довіра is processed by a platform-level policy, not by the tenant programme.

The `TrustLedger` aggregate and `ReputationScore` read model live in the
**Practitioner** bounded context (and equivalent for Studio and Student).

---

## Relationship to Monetisation

Довіра is the flywheel for the freemium model:

- Practitioners build Довіра **freely**, using open-source kernel tools.
- High Довіра attracts studio collaboration requests → paid organisational layer activates.
- Studios with high Довіра attract high-Довіра practitioners → self-reinforcing loop.
- Student Довіра unlocks perks and priority access → retention incentive.

Довіра itself is never sold or purchasable (constitutional invariant #4).

See `product/licensing-and-monetization.md` for the free/paid tier boundary.

---

## Trace IDs

- `TRC-MISSION-001` — philosophical foundation (`product/mission.md`)
- `TRC-TRUST-ECONOMY-001` — this document
- `TRC-REPUTATION-001` — reputation event matrix (referenced in Epic #451)
- `TRC-PRACTITIONER-FIRST-001` — practitioner domain model (Epic #452)

## Open Items

The following require future ADR or decision-log entries before implementation:

| Item | When to resolve |
|---|---|
| Complete act taxonomy and delta weights | Before Practitioner context blueprint |
| Altruism multiplier thresholds and M values (DEC-024) | Before trust delta implementation |
| Tier label thresholds (new / established / trusted) | Before public discovery implementation |
| Порука credit magnitude and expiry within tenant context | Before StudioCollaboration feature |
| Blockchain ADR | Post-MVP |
| Cross-border GDPR scope for anonymised ledger | Before M4 compliance work |
