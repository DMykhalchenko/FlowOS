# Довіра Mechanism Spec

Trace ID: TRC-TRUST-MECH-SPEC-001
Status: Current-truth specification. Consolidates TRC-TRUST-MECH-RES-001,
TRC-TRUST-MECH-RES-002, TRC-TRUST-DRAFTS-FRAMING-001, and session resolutions
TRC-TRUST-MECH-EDGE-001/002, TRC-TRUST-MECH-RES-003..009.
Resolution logs were archived to _archive/product/, deleted with the rest of
_archive/ in #4348 (recoverable via `git log`). Do not append resolution
archaeology here — update the current-truth sections directly.
Related: trust-economy.md (7 invariants), product-constitution.md,
constitutional-mechanism-gap-map.md, docs/domain/intent-commitment-event-spec.md,
docs/domain/decision-log.md (DEC-017, DEC-023, DEC-024, DEC-025, DEC-027).

---

## Telos: conscience, not efficiency

The Довіра mechanism is not a lubricant that makes transactions faster. It is a
**moral constraint on the order itself** — a limiter that says "this is not allowed"
even when it would be more efficient.

Covey's machinery (ledger, factors, rank) is borrowed; **its purpose is inverted:**
- Covey: trust so the system runs faster (efficiency within the given order).
- FlowOS: trust as a boundary on what the order may do (SaaS-совесть — a SaaS conscience).

The 7 constitutional invariants in `trust-economy.md` are this telos codified. A
mechanism that serves efficiency inside the existing order is wrong; a mechanism that
acts as a moral limiter is right. The invariants are the criterion's codification —
checking a proposition against the invariants and checking it against the telos is the
same watershed seen from two sides.

---

## Core loop (DEC-017)

```
public act → immutable ledger entry → derived balance
```

- **Довіра changes only when a verifiable, observable, attributable public act occurs.**
  No background decay. No cron adjustments. No admin correction.
- **Balance is always derived from the append-only ledger** — never stored as a
  mutable field (constitutional invariant 6).
- **The system records facts; it does not judge.** No automated pipeline emits a trust
  delta as its own act. Automated processes may record the facts of an act (e.g. slot
  fulfilment), but the trust delta flows from the participation of human actors in that
  act, never from a system evaluation of it (invariant 3 / DEC-023).

---

## Weights: additive × multiplier (DEC-024, DEC-027 — Decided)

Every act delta is computed as:

```
Δ = base_delta(act_type) × M(act_attributes)
```

1. **Base delta** — additive; determined by act type from a versioned configuration.
2. **Multiplier M** — derived from objective, verifiable attributes of the act record:
   - Fee present → M = 1.0 (no amplification)
   - No-fee / community / charitable marker → M > 1.0
   - Actor incurred personal cost (e.g. emergency substitution without pay) → M ≫ 1.0

M is **never derived from actor self-declaration** (self-declaration is gameable).
Context deception — a declared act context that participants consistently signal as
misrepresented — carries a **negative multiplier** (DEC-025).

**DEC-027 (Decided): Neutral 1.0 weights until community; multipliers activate with
community, forward-only.**

Pre-community phase: all M values are neutral (1.0). Every act of kept constancy weighs
equally. Multipliers (altruism ×M>1, costly altruism ×M≫1, deception ×negative) are
switched off — they wait for a community to govern them. Neutral weight is not a founder
decision on contested values; it is the absence of judgment, leaving amplification to
the body constitutionally entitled to decide it.

When a community exists, multipliers activate under community governance and apply
**forward only** — the immutable ledger is never re-priced retroactively. Acts recorded
in the neutral phase keep their neutral weighting permanently.

**Trust-delta implementation is unblocked.**

Weight parameters (base deltas, M values) are **community-governed** once a community
exists:
- Versioned, publicly auditable configuration
- Platform implements weights; community decides them
- Platform retains veto only over proposals that violate constitutional invariants

---

## TrustRank: REMOVED

TrustRank in its PageRank/transitive form imports third-party influence: an actor's
rank depends recursively on the rank of those who trust them. This **violates
invariant 2 (no hearsay)** — and is the exact structure that enables collusion-ring
gaming. Mitigations (decay factor, ring detection) are an arms race, not a structural
defense.

**TrustRank is removed as a weight source.**

The anti-corruption concern it addressed is handled structurally instead: to inflate
standing you must have real participated acts with real people, not a ring of mutual
grants. The only path to Довіра is genuine participation.

A signal's weight still reflects the emitter's standing — but that standing is derived
from acts the emitter personally participated in, not from a transitive network graph.

---

## Trust ≠ Mastery (RES-007)

Mastery and trust are different in kind and must never be merged in one mechanism.

| | Mastery | Trust (Довіра) |
|---|---|---|
| Shape | An **ascending curve** — to grow you must surpass your former self | A **held horizontal line** — keeping your word, again and again |
| Measured by | **Height reached** | **Absence of breaks over time** |
| Standing still | Relative decline (others rise) | Maximal trust (you keep delivering) |
| Needs | New achievement | Unchanging reliability |

Довіра measures **constancy** — the volume and duration of kept commitments. It does
not measure growth, skill, or height. "Kept their word for five years" is not rent and
not mastery — it is proven constancy over time, and it legitimately means more than
"kept their word for a month" because constancy is only provable across time. Time here
is the medium in which constancy demonstrates itself, not a source of authority.

**Щаблі (Намір→Учень→Практик→Майстер→Наставник) is removed.** It is a mastery
ladder — growth, height, ascending tiers. Putting it inside the trust ledger conflates
two things with opposite laws (growth vs constancy). Mastery, if ever modelled, belongs
in a practice/discipline domain, never in the Довіра ledger.

This clarifies **invariant 1 (no decay):** decay would punish lack of growth — but
trust requires no growth, only constancy. "No decay" is a direct consequence of trust
≠ mastery.

---

## Act = convergence of three contributions (RES-005)

An act is the **meeting of three contributions of different natures**; without any one,
there is no act:

| Contribution | Provided by | Nature |
|---|---|---|
| **Умови / Conditions** — access to physical space | **Host** | place |
| **Знання / Knowledge** — knowledge, practice | **Teacher (Practitioner)** | skill |
| **Допитливість / Curiosity** — active seeking, not passive interest or mere attendance | **Student(s)** | the student's committed role; recorded by presence, never measured |

Naming and the eligibility rule are those of `trust-mutability-three-contributions.md`
(TRC-TRUST-3CONTRIB-001, confirmed v3, canonical): trust is mutable only when all three
natures are present, and the third must come from an independent actor. **Presence is how
the fact is recorded (the presence-key), not what the student's contribution is** — the
system records that the role was committed and never judges how curious the student was.
This table said «Presence / attendance» until the two documents were reconciled.

The physical gathering IS the act. The presence-key does not create proof of a meeting
that might not happen — it records the fact of a gathering that physically occurs.
Contributions converge → act occurred.

**Host = responsible person for the space (ownership-agnostic).** The Host is the
person responsible for the space regardless of ownership form: may be the owner of the
premises, or someone renting the space for an activity. What makes someone the Host is
responsibility for providing the space on stated conditions, not title or ownership.
In the act the Host represents the space (a condition of place), not themselves as a
teacher. The person is responsible; the contribution is the space.

### Trust moves on edges of matching nature

The three contributions are necessary conditions of different nature — trust moves on
**edges that match the contribution**:

- **Student ↔ Teacher** — trust about **knowledge** (was the practice/teaching real
  and valuable). The Host does NOT touch this edge (not theirs; invariant 2/3).
- **Student ↔ Host** — trust about **space and honoured conditions** (clean, safe, as
  promised). Each student may move this independently.
- **Teacher ↔ Host** — trust about **space and honest partnership** (conditions met,
  terms honest).

**No Student ↔ Student edge from co-attendance.** Co-present students were not in an
act with each other (neither taught nor hosted the other). Confirmation runs only along
real act edges — this is the critical anti-gaming property: all-to-all confirmation
would recreate the transitive N×N inflation that TrustRank removal was designed to kill.

---

## Role-in-act rule (EDGE-001)

**One act → one person → one role.** The presence-key assembles only if **roles are
filled by different people** — otherwise witness collapses into self-confirmation, which
violates the independence required by invariants 2 and 3.

Concretely: a person who owns the studio and is also a student in it cannot serve as
Host-witness for an act in which they are also the student. Resolution: use mutual
participant confirmation (the teacher confirms the student's presence, the student
confirms the teacher's), or assign the visiting teacher the witness role for that act.
A person cannot witness their own participation.

---

## Presence without an independent Host — why mutual confirmation needs no anti-gaming hardening (EDGE-001 clarification, RES-010)

When there is no independent Host (the teacher rents a space and runs the session, or a
session happens where no separate person is responsible for the space), the Host
contribution **collapses into the teacher**. Presence is then recorded by **mutual
confirmation** between teacher and student(s) — each confirms the other's presence
(EDGE-001 resolution). This is a fully valid way for trust to move; it is **not** a
degraded or "weaker" mode requiring extra protection. The reasoning, recorded so it is
not re-litigated with imported marketplace logic:

- **Trust is the value of the two, not a public metric.** TrustRank is removed; trust
  moves on **pair edges**, never into a public score. A confirmed act between teacher and
  student is a value meaningful **to them**, convertible to no third-party advantage
  (no rank, no ordering, no visibility uplift over others).
- **Therefore "collusion" is self-defeating, not a threat.** Two parties confirming a
  meeting that did not happen would inflate only a value that is meaningful to *them* and
  buys *them* nothing externally — they would be deceiving themselves. There is no third
  party misled, no advantage extracted. The incentive to game is absent, so there is
  nothing to defend against. (This is the same structural property as TrustRank removal:
  the only path to Довіра is genuine participation, because inflated Довіра is worthless.)
- **The independent Host therefore strengthens the *reliability of the recorded fact*,
  not "defense against gaming."** A neutral witness makes the occurrence-record sturdier,
  but its absence does not open a gaming hole — because the hole would lead nowhere.
- **The one hard requirement remains the role-in-act rule: ≥2 different people.** Not as
  anti-collusion, but as the logical floor of "a meeting occurred" — one person is not a
  meeting and cannot witness their own participation. A teacher running a 1-on-1 with a
  student satisfies this (two different people); a single person recording themselves does
  not.

Design consequence (for street/no-host sessions, the practitioner-as-host case, and a
teacher operating over a studio that is not in the system): **trust moves normally via
mutual confirmation; device codes (QR/rotating) remain an *optional* reliability
strengthening, never a requirement** — because there is no gaming incentive that would
make them necessary. Do not gate no-host acts behind extra hardening.

---

## Walk-in: commit-on-presence (EDGE-001)

The slot (pre-signed contract) supports **late participant addition**: the Host adds
the walk-in at session start using the same presence-recording act used for booked
participants. Constitutionally clean (Host's act, Host's income).

**The walk-in's Намір stage collapses:** they declared no prior intent; they commit by
presence directly. Intent→Commitment two-stage shortcuts to Commitment-on-arrival. This
is a documented variant in the act taxonomy (Epic #452 authoring), not a violation.
No "broken Намір" is possible for a walk-in (they promised nothing in advance); only the
post-act optional weighted signal applies.

**Dormancy (#3241/#3254/#3089, amended by DEC-148, ratified 2026-09-27).** A walk-in the host marks is
dormant: the marker is both the only source and the beneficiary, so its reflection edges are
not offered. It wakes in one of three ways, each of which is the walk-in's own act:
- their own word — `ConfirmOwnPresence` before the seal, `CorroborateWalkInAfterSeal` after it;
- a code sent to their own phone, confirmed as they are added (rule 1, `AttachConfirmedWalkIn`);
- their own provider-settled payment for this class **and** the conductor's Present mark standing
  at the seal (rule 2). Cash at the desk is the conductor's word and does not count; payment
  alone, or the mark alone, never wakes.

Waking makes the reflection edges offerable — each still needs a person's signal, so money
never becomes Довіра (`trust-economy.md` §4). It also releases the attendance credit the seal
withheld (DEC-149): while a walk-in sleeps, neither the host's nor the teacher's ledger gains the
`AttendanceConfirmed` entry its presence would give, because the host who marked it is the one
that entry credits. The credit is deferred, not dropped — it lands when the walk-in wakes, as it
would have for a booked student, and never if it does not. Neither a code nor a payment proves identity;
that limit is accepted under RES-010 (DEC-148).

---

## Group class structure (K5 — closed)

A group class = **one teacher, N students, one Host slot.** Structurally it is **N acts
sharing two of the three contributions** (Host and Teacher are common; student
contribution multiplies):

```
{student_1, Host, Teacher}
{student_2, Host, Teacher}
...
{student_N, Host, Teacher}
```

Trust-edge consequences:
- **Student_i ↔ Teacher** — one edge per student (N signals possible).
- **Student_i ↔ Host** — one edge per student (N signals possible).
- **Teacher ↔ Host** — **one edge per session**, not per student. One signal each
  direction regardless of class size.

Students do not confirm each other from co-attendance (anti-gaming — see act edges rule
above). Each student↔teacher edge is confirmed along that edge (mutual confirmation, K3
base). Host and teacher confirm their partnership once.

---

## Partial participation: no duration tracking (RES-003)

**No tracking by duration, ever.** Arrival/departure during a live session is a matter
between the person and the teacher — not the system's.

- The system does NOT record arrival/departure times, does NOT compute "present X of Y
  minutes," has no concept of "partial presence" as a measured value.
- Presence is **binary at the fact level**: the person was part of the act, or was not.
  If they were physically there (even partly), the presence-key assembled → the act
  occurred → they are eligible for the optional post-act trust signal.
- **Partiality lives only in human judgment.** The teacher may reflect an early leave or
  late arrival in their optional trust act — or not. The system neither knows nor scores
  it.

Measuring duration = system-as-judge (invariant 3 violation). This sits alongside the
prior bans on decay, auto no-show penalty, and TrustRank: all are the same principle
— the system records facts, humans move trust.

---

## Host = witness anchor (invariant 2, DEC-023)

The Host's core contribution is **physical space**: they make the teacher↔student
meeting real, bodily, witnessed. This makes the Host a **direct participant** in the
act (provided the space, witnessed presence) — which satisfies invariant 2.

**What the Host does:**
- Witnesses the occurrence fact: "this meeting physically happened here, both present."
  Proof of occurrence, not proof of quality.
- Contributes one required part to the presence-key (see below).
- Records attendance — which is also the Host's income accounting (incentive alignment).

**What the Host never does:**
- Judges the quality of the teacher↔student relationship.
- Moves the trust scales inside the teacher↔student pair. The Host's act proves
  the meeting occurred; it says nothing about whether the meeting was good.
  (Moving pair-internal trust from a third-party position would violate invariants 2/3.)

Trust within the teacher↔student pair is moved only by those two, each via their own
optional weighted act. The Host's part is orthogonal.

Anti-gaming property: the physical-witness requirement means fictional meetings cannot
inflate trust. The Host's part is required to prove a body actually gathered.

> **But the Host-witness is not the *only* valid presence record** — see "Presence
> without an independent Host" above. When no independent Host exists, mutual
> confirmation between teacher and student is a full substitute, because inflated trust
> is worthless (no public metric to game). The independent Host adds reliability to the
> fact-record; it is not a precondition for trust to move.

---

## Slot = pre-signed contract (closes OPEN-K2)

The slot is not an ad-hoc key waiting for unknown parts to materialise. It is a
**pre-defined contract with named participant-slots**, authored by the Host at
creation time. The presence-key simply collects signatures onto an already-defined
contract.

**Presence-key assembly sequence:**

| Step | Actor | Act |
|---|---|---|
| 1 | Host | Creates slot → **Host's part laid** (pre-signed contract exists) |
| 2 | Practitioner | Arrives at the host space → **Practitioner's part added** |
| 3 | Host | Records client as present → **Client's part added** (also the Host's income) |
| — | — | **Presence-key assembled → act occurred** (or non-fulfilment recorded) |

**OPEN-K2 (brittleness) is closed:** a missing part is not a mysterious key failure
— it is a **recorded non-fulfilment of a known contract**. If the teacher does not
show, that is a contract fact, on which affected participants may optionally move trust.

**Incentive alignment (design strength):** the Host records attendance because it is
their own income accounting. Honest recording is aligned with the Host's self-interest
— the presence-part is reliable by incentive, not by enforcement.

---

## Presence-key: domain abstraction (K3 — closed architecturally)

K3 (proof of participation) is a **domain abstraction with swappable implementation**,
defined as a domain port — e.g. `IPresenceProof` — meaning "the required parts
assembled, the act occurred," with named, distinct participant roles (per the
role-in-act rule).

**First implementation (the simplest that satisfies the edge tests):** mutual human
confirmation (participants confirm each other) with the Host as witness anchor when
independent. Survives the dead-phone test (host records without participant device) and
the combined-roles test (witness and participant are different people). Device codes
(QR/rotating) may be added as optional strengthening; they are never the required link.

**Crypto is an optional later implementation** of the same port — added only if/when
portability of proof beyond the platform is actually needed.

**Shamir's Secret Sharing is explicitly NOT a fit** (recorded so it is not revisited):
1. There is no secret to reconstruct. The presence-key must prove specific people
   participated — authentication/proof-of-participation, not secret-sharing.
2. No dealer. No pre-known secret exists; participants generate confirmation by the
   fact of presence.
3. The K-of-N threshold is an anti-feature here. Shamir makes shares
   interchangeable/anonymous within the threshold; this model requires specific,
   identified participants (trust moves between named people). Opposite requirements.
4. Shamir does not prove physical presence — shares can be forwarded to an absentee.

**If/when a crypto layer is built:** NOT secret-sharing, but **identity-preserving
signature aggregation** — each participant signs "I participated in act X" with their
own key; the proof is a set of signatures from specific, identified participants
(multi-signature / threshold signatures that retain who signed). Shamir hides *who*;
this model must know *who*.

---

## Presence-key ≠ quality verdict (OPEN-K1 — held)

The assembled presence-key proves **the act occurred** (or that a specific
non-fulfilment happened). It does **not** assert that the session was good, and it
does **not** force any participant to issue a trust signal.

**Trust movement is separate, optional, and per-participant:**
- Each participant independently issues or withholds a weighted trust act.
- Presence in the assembled key → eligibility to issue a trust signal.
- Withholding the signal → no delta; the ledger is unaffected.

The Host's part in the presence-key may additionally carry a bidirectional fact:
"teacher was present" or "teacher did not show." Both are facts, not evaluations. A
no-show becomes a recorded contract fact on which the affected participant may
optionally move trust — the system still does not judge (invariant 3).

This split is constitutional: the system records facts (occurrence); participants
express values (trust). Conflating them would make the system a judge.

---

## Teacher↔Student relationship (RES-009)

### Stored, not derived — the structural principle

The teacher↔student relationship is **explicitly stored at the platform level**,
not derived from act history. This is a constitutional principle:

If the relationship existed only as a derivative of acts, it would not solve studio
capture — it would worsen it. Acts happen in studios; if the relationship is "history
of acts," the studio where sessions occurred effectively holds the evidence of the bond.
**An explicitly stored relationship at the platform level (IPlatformOwned, no TenantId)
is the structural defense:** the bond belongs to the pair, lives outside any studio,
and no studio can appropriate it because no studio stores it. This is market-thesis
made concrete.

The relationship can exist independently of acts (a teacher may have a relationship with
a student before any sessions) — because it is stored explicitly, not inferred. The
relationship is primary; acts are what happen along it.

### Shape: directed graph — two independent edges

- **teacher → student**
- **student → teacher**

Two directions, stored independently. Each side owns and controls their own outgoing
edge. Either side severs their direction independently (teacher stops considering
someone a student; student withdraws). The relationship is **platform-scoped**
(IPlatformOwned, no TenantId) — portable across studios, never tenant-owned.

### Three functions

1. **Student sees which hosts have slots with their teacher.**
   Query: relationship(student → teacher) × slots(teacher, host). The directed edge
   gives "who my teachers are"; slots are host-attached.

2. **Teacher sees "my students."** The teacher → student edges enumerate them.

3. **Teacher notifies students — in-product only; data is not handed over.**
   Notifications delivered inside the product (via INotificationChannel). The teacher's
   edge grants the right to send through the platform — NOT possession of the student's
   contact details. No student data transferred to the teacher beyond the necessary
   minimum (display name to address them — not phone/email as an exportable asset).
   The student controls their inbound edge: severing it stops the teacher's ability to
   reach them.

### Privacy-symmetric design

The relationship protects **both** sides: the teacher from studio capture AND the
student from becoming a contact-list asset. The teacher holds a channel right, revocable
by the student — not an extractable student database.

Constitution Article II (no data-as-asset): teacher holds a channel right, not the
student's contact data. The student is not a harvestable asset — neither for the studio
nor for the teacher.

### Edge ≠ ledger (critical)

Severing a relationship edge does **NOT** erase or modify the Довіра ledger. Past acts
remain recorded immutable facts. The edge governs current connection and channel-right;
the ledger governs history. Severing connection never rewrites act history.

---

## Remaining OPEN items

| ID | Question | Status |
|---|---|---|
| K4 | Online events have no physical Host anchor → a separate proof-of-participation mechanism is needed. **Only the physical-presence model is the working baseline.** Online deferred. | Deferred |

Closed: K1 (held — quality verdict stays with participants, not presence-key), K2
(slot-as-contract), K3 (domain port IPresenceProof; first impl = mutual confirmation;
Shamir rejected with reason; signature-aggregation noted as crypto direction if needed),
K5 (group = N shared-vertex acts; nature-matched edges; no student↔student),
RES-010 (presence without independent Host = mutual confirmation, valid and
un-hardened — inflated trust is worthless, so no gaming incentive; ≥2 different people
is the only floor).

---

## Layer B target-model diagrams

> Built from this spec (Layer B — target model). Not from existing source code.
> Use for planning and design review.

### Diagram 1 — Trust act flow

```mermaid
sequenceDiagram
    actor H as Host
    actor T as Practitioner
    actor C as Student
    participant L as Trust Ledger

    H->>L: Create slot<br/>(Host's part — pre-signed contract)
    T->>L: Arrive at host space<br/>(Practitioner's part)
    H->>L: Record client presence<br/>(Client's part — Host's income)
    Note over L: Presence-key assembled → act occurred

    opt Weighted trust act (per participant, independent, optional)
        T-->>L: Trust signal for Student (Δ × M)
        C-->>L: Trust signal for Practitioner (Δ × M)
        H-->>L: Trust signal for Practitioner (Δ × M)
    end
    Note over L: Append-only · balance derived, never stored mutable
```

### Diagram 2 — Human-first facets

```mermaid
stateDiagram-v2
    state Person {
        [*] --> Registered
        Registered --> Practitioner : declares Намір as Practitioner
        Registered --> Student : declares Намір as Student
        Practitioner --> Host : offers physical space
        Practitioner --> Student : both facets active
        Student --> Practitioner : upgrade path
    }

    note right of Person
        Identity (UUID) and Довіра ledger
        live at Person level — not per facet.
        Activating or deactivating a facet
        does not reset or split the ledger.
        Host is a mode of the Practitioner
        facet, not a separate account.
    end note
```

### Diagram 3 — Trust mechanism components

```mermaid
flowchart TD
    NI[Намір declaration] --> SL["Slot — pre-signed contract\nHost's part at creation"]
    SL --> TP[Practitioner's part on arrival]
    TP --> CP["Client's part on recorded presence\n(Host's income accounting)"]
    CP --> PK{Presence-key\nassembled?}
    PK -- yes --> AO[Act occurred\nimmutable ledger entry]
    PK -- no --> NF[Non-fulfilment recorded\ncontract fact]
    AO --> OPT[Optional weighted trust act\nper participant, independently]
    NF --> OPT
    OPT --> LD[Довіра ledger\nappend-only]
    LD --> DB[Derived balance\nnever stored as mutable field]

    subgraph W ["Weight model — DEC-024 / DEC-027 Decided"]
        WA[Base delta\nby act type] --> WM["× Multiplier M\nderived from act attributes"]
        WM --> WG["Neutral 1.0 until community\nMultipliers activate with community · forward-only"]
    end

    OPT -.->|uses| W

    subgraph HA [Host = witness anchor]
        HS[Witnesses occurrence fact]
        HS --> SL
        HS --> CP
        HS -.->|"never moves"| HJ["teacher↔student\ntrust pair"]
    end
```

---

## Layer C note

When migration planning begins, extend these diagrams with a Layer C overlay showing
the current implementation in source vs the target model above. The overlay reveals
the migration gap concretely — what exists, what must be built, what must change.
Layer C is not needed until active implementation of the trust engine starts.
