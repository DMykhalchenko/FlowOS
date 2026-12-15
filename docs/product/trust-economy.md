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
5. **Non-negative.** Довіра ≥ 0 at all times. A negative delta that would push the balance
   below zero leaves it resting at zero — Довіра is never negative, on any surface.
   **Carried, not absorbed** (DEC-079, #4030): the ledger's own sum keeps descending, and later
   positive acts repay it before the balance rises again. The floor is a floor on the *number*,
   not a discharge of the history. Carry is what makes the balance commutative — a running floor
   would make it depend on the order entries happened to be *saved* in, so the same acts would
   score differently by whichever participant reflected first. The actor themselves can see they
   are at the floor and what it will take to leave it (invariant 7 entitles them to their own
   history); nobody else can, because to everyone else the balance is simply zero.
   The wording here said "absorbed" until #4030 and meant only "the balance stays at zero" —
   read as discharge it described a system that was never built.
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

The complete act taxonomy and their delta weights are defined in the domain blueprint —
authoring still pending. Epic #452, the former routing vehicle, is CLOSED (2026-06-05);
this work needs a live tracking issue instead.

---

## Act Weight Model — Additive and Multiplicative Factors

Not all acts are equal in trust weight. The model distinguishes two orthogonal
dimensions of an act's trust impact.

### Additive factor — the base delta

Every act produces a base trust delta determined by its type and outcome.
This is the additive layer: performing more acts accumulates more Довіра linearly.

### Multiplicative factor — participant-evaluated context

The context of an act can amplify or reduce its base delta through a multiplier.

**Evaluation is the exclusive prerogative of participants.** Whether a declared
intention matched the actual act is judged only by the actors directly connected
to it — never by the system. The declaration of Намір is itself an act; whether
that intention was honoured is assessed by the other participants who were present.

This closes the verification loop for altruism: a practitioner can mark a session
as community, but the participants signal whether that framing was genuine. The
system records the signals; participants supply the judgment.

| Act context | Multiplier direction | Verification |
|---|---|---|
| Act with financial component (fee confirmed by payment layer) | ×1.0 — base | System-derived from payment record |
| Act without financial component (fee = 0, confirmed by payment layer) | ×M > 1.0 | System-derived + participant signal |
| Act at personal cost to the actor (emergency cover, waived fee for hardship) | ×M >> 1.0 | System-derived cost evidence + participant signal |
| **Intentional deception** — declared intention contradicted by participant signals | **Negative multiplier** | Participant signals diverge from declared act context |

### Intentional deception as a negative multiplier

Declaring an act as altruistic and having participants signal the opposite is not
a neutral non-event — it is a worse act than simply doing nothing. Deception of
declared intention is treated as a distinct act category carrying a negative
multiplier on the base delta.

This is not about mistakes or mismatches of expectation. It requires a pattern:
a declared context that participants consistently experience as misrepresented.

The deception multiplier is the system's only mechanism for distinguishing
low-quality actors from genuinely malicious ones. It is correspondingly weighted.

### Порука — endorsement with the same multiplier logic (multiplier deferred post-MVP)

> **The base endorsement is shipped; the multiplier logic below is deferred.**
> `StudioCollaboration.GrantPoruka()` records the endorsement and prices it neutral
> (DEC-020, corrected #4369) — Порука is co-signed risk, not balance transfer, and
> the multiplicative amplification this section describes is forced neutral pre-community
> like every other multiplier (DEC-027). See gap-map GAP-4.

Порука (studio endorsement of a practitioner) is subject to the same multiplicative
model. A studio that endorses an emerging practitioner — someone with low Довіра,
unproven track record, genuine potential — performs an altruistic act:
it accepts reputational risk to give someone a fair start.

This act earns the studio a trust multiplier: studios that develop talent are
recognized differently from studios that only endorse the already-successful.
The environment rewards giving opportunities, not just associating with safety.

Conversely, a studio that endorses fraudulently (endorsing someone they know to be
unreliable) carries the deception multiplier if participants later signal the
mismatch. Порука is costly when abused — and rewarding when genuine.

### Student Довіра — the collective threshold

Student trust is not merely a points counter. It is an **access credential**.

High-trust practitioners and studios set implicit trust thresholds — not
administratively, but through the natural mechanics of the system. A student
without Довіра is visible but does not pass the signal that attracts high-trust
practitioners to accept them. The environment itself creates a filtering effect:

```
High-trust environment  →  rewards reliable students
                        →  discourages unreliable ones
                        →  practitioners and studios in high-trust environments
                           attract students who want to belong there
```

This is collective upbringing, not exclusion. A student at zero Довіра is not
blocked — they start at Намір level and earn access through consistent acts.
The environment does not allow mixing of genuinely reliable actors with
demonstrably unreliable ones at the higher trust tiers.

### Design principle

```
Commercial acts         → Довіра grows linearly      (×1.0)
Altruistic acts         → Довіра grows faster        (×M > 1.0)
Costly altruism         → Довіра grows fastest       (×M >> 1.0)
Порука of emerging talent → Studio Довіра multiplied  (×M > 1.0)
Declared deception      → Довіра penalised           (×negative)
```

### Pre-community phase — multipliers forced neutral (DEC-027 / INV-TRUST-008)

**The multiplier model is defined but forced neutral (M = 1.0) until community governance.**
In the pre-community phase, all M values are neutral: every act of kept constancy weighs
equally. Multipliers (altruistic ×M>1.0, costly altruism ×M≫1.0, deception ×negative)
are **switched off** — they wait for a community to govern them.

Neutral weight is not a founder decision on contested values; it is the absence of judgment,
leaving amplification to the body constitutionally entitled to decide it. The invariant
`INV-TRUST-008` enforces this: any non-neutral multiplier throws until community governance
activates. Activation is **forward-only** — acts recorded in the neutral phase keep their
neutral weighting permanently; no retroactive re-pricing.

Ontology (multiplier exists) and phase (=1.0 now) coexist. The table above describes the
structural model; it does not imply these values are currently active.

### Weight governance — a community prerogative

The specific values of M, the base delta weights per act type, and the milestone
thresholds are **not set by the platform**. They are set and adjusted by the
community of actors who have earned standing to participate in governance.

This is consistent with the deeper logic of the system: if trust is formed by
participant acts and evaluated by participants, then the weights that determine
how much those acts are worth should also be a participant prerogative — not a
platform decision made unilaterally and imposed on the community.

The practical mechanism mirrors the constitutional governance model
(`docs/process/constitution-governance.md`):
- Act weight parameters live in a versioned, community-owned configuration
- Changes require a quorum of actors who have reached Майстер щабель or above
- The platform implements the weights; the community decides them
- The platform retains veto only over changes that would violate constitutional
  invariants (e.g. making Довіра purchasable, creating negative balance floors)

This is a post-MVP governance milestone. Before the community is large enough,
initial weights are proposed by the founding team and published openly for
community review. No weights are "hidden parameters" — all values are public,
versioned, and auditable. See DEC-027.

### Boundary conditions

- The multiplier applies only after constitutional invariants #2 and #3 are met.
  It is an amplifier of a valid act, not a bypass.
- Multiplier thresholds and exact M values are governed by the community (DEC-027).
- Participant signals are themselves acts — they carry the same shared-act invariant.
  A participant who signals deception without having been directly involved in the
  act is themselves subject to the deception multiplier.

---

## Намір — The First Act

**Намір** (Intention) is the minimum public act required for an actor to become
visible on the platform. It is the zero-to-one moment.

- For a Practitioner: completing a public profile (name, discipline, at least one
  availability window, or a published public page).
- For a Studio: publishing a studio profile with at least one active schedule.
- For a Student: registering and making a first booking attempt (confirmed or waitlisted).

Until Намір is declared, the actor exists in the system but is not discoverable.
After Намір, the actor is visible in discovery results. Where they appear is decided
by relevance (discipline, place, time, existing relationship), never by Довіра
(Article II.2, DEC-035, DEC-102).

Намір is the condition of being found, not a Довіра delta: visibility does not depend on
the balance, and a balance cannot buy a better position.

---

## Visibility and Ranking

All actors who have declared Намір are visible in public discovery. Довіра is **not**
a ranking input: it is formative (a mirror of constancy) and structural (portable,
anti-lock-in), never a gating or ranking lever. Making it one would turn it into a
shopping signal and re-functionalise what Article II.1 refuses to sell
(Article II.2 as corrected by DEC-102; decided in DEC-035).

```
Visibility = f(Намір declared)                              — binary: yes/no
Rank       = f(relevance: discipline, place, time, existing relationship)
             — no Довіра term, no payment term
```

Low Довіра → exactly as visible as any other actor with the same relevance.
No Намір → not visible.

A person sees their own balance and history; no discovery surface shows anyone
else's (invariant 7, DEC-035).

---

## Lifting from Zero

An actor at zero Довіра (after negative acts have consumed all earned trust) is
not blocked and not hidden: discovery does not read the balance at all. Recovery path:

1. Continue performing positive acts.
2. Accept tenant-level Порука (see below): a studio's co-signed endorsement within its own context.
3. Platform may offer structured "recovery challenges" (gamification layer) whose
   completion generates positive act events.

There is no administrative reset or shortcut. Recovery is earned.

---

## Tenant-Level Порука (Endorsement)

> **Base endorsement shipped; magnitude/visibility mechanics deferred post-MVP** (corrected
> #4369 — this previously read "not a currently active feature", which was stale).
> `StudioCollaboration.GrantPoruka()` is live and records the endorsement below. It is
> co-signed risk (the endorser binds their own standing to the outcome), NOT a transfer of
> Довіра balance. What remains deferred: the accountability leg is tracked as #4370; the
> tenant-local display of the endorsement described below has no surface to attach to yet
> (and, by DEC-035/DEC-102, it never becomes a ranking input). See gap-map GAP-4 for scope status.
>
> **UI copy renamed, this mechanism's name did not (#6312, DEC-020 amendment).** «Порука» below
> is the domain/product name for the mechanism — unchanged. What a user reads in the product
> is a different term as of #6312: badge «Студія ручається» (EN "Vouched for by the studio"),
> action «Поручитися» (EN "Vouch for"). The old word read as «кругова порука» (mutual
> cover-up) or loan-guarantor vocabulary to a Ukrainian reader — the opposite of what this
> section describes.

**Порука** is a trust delegation mechanism that operates at the **tenant level**,
not the platform level.

- A **studio** can grant a Порука credit to a practitioner it collaborates with.
  This signals to that studio's students that the studio endorses them. It is not a
  ranking input (DEC-035, DEC-102).
- A **practitioner** can signal confidence in a studio (e.g., by actively promoting
  it to their student base or by accepting collaboration terms publicly).

Порука is **not** a transfer of platform Довіра. It is a tenant-scoped endorsement
signal that is shown within the studio's context only. It does not change anyone's
position in discovery.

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

## Trust Milestones — Щаблі — REMOVED (2026-08-19)

**Щаблі is removed from the trust mechanism entirely** — RES-007
(`trust-mechanism-spec.md` §"Trust ≠ Mastery") established that mastery and
trust are different in kind and must never be merged in one mechanism; this
section (which still described Щаблі as a live, designed mechanism) was the
last carrier of the removed concept in the constitutional/product layer.
Ratified by owner ruling 2026-08-19 (DEC-068, `constitution-governance.md`
Amendment History 1.1): "Щаблі is a rudiment, remove it." Mastery is **not**
relocated to the discipline domain as "practice stages" — it leaves the
product entirely.

Historical text (stages, GDPR-portability design, W3C VC intent) was preserved
at `_archive/product/trust-milestones-щаблі.md` for record only; that folder
was deleted in #4348 and the text is recoverable via `git log`, not a live
path — do not resurrect it as current design. The GDPR-portability capability it described
is orphaned by this removal and deliberately deferred as a separate tracked
post-MVP task (#4195, see also `decision-log.md` DEC-068), not silently dropped.

For the current discipline/practice model (no named stages) see
`docs/product/discipline-taxonomy.md`.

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
- `TRC-REPUTATION-001` — reputation event matrix, authoring still pending. Epic #451, the former
  routing vehicle, is CLOSED (2026-06-05); this work needs a live tracking issue instead.
- `TRC-PRACTITIONER-FIRST-001` — practitioner domain model (`architecture/domain/practitioner-first-blueprint.md`)

## Open Items

The following require future ADR or decision-log entries before implementation:

| Item | When to resolve |
|---|---|
| Complete act taxonomy and delta weights | Before Practitioner context blueprint |
| Act weight governance mechanism — community quorum design (DEC-027) | Before trust delta implementation |
| Altruism multiplier M values (DEC-024) | Community-governed per DEC-027 |
| Deception signal threshold — "consistent pattern" definition (DEC-025) | Community-governed per DEC-027 |
| Milestone stage thresholds and credential format (DEC-026) | Community-governed per DEC-027 |
| Tier label thresholds (new / established / trusted) | Before public discovery implementation |
| Порука credit magnitude and expiry within tenant context | Before StudioCollaboration feature |
| Nastavnik stage verification — "investment in others' growth" definition | Before milestone implementation |
| W3C Verifiable Credentials ADR | Post-MVP |
| Blockchain ADR | Post-MVP |
| Cross-border GDPR scope for anonymised ledger | Before M4 compliance work |
