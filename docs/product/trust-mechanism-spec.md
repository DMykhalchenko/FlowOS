# Довіра Mechanism Spec

Trace ID: TRC-TRUST-MECH-SPEC-001
Status: Current-truth specification. Consolidates TRC-TRUST-MECH-RES-001,
TRC-TRUST-MECH-RES-002, and TRC-TRUST-DRAFTS-FRAMING-001. Resolution logs archived
to docs/product/_archive/. Do not append resolution archaeology here — update the
current-truth sections directly.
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

## Weights: additive × multiplier (DEC-024, DEC-027)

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

Weight parameters (base deltas, M values, milestone thresholds) are **community-governed**
(DEC-027 — `docs/domain/decision-log.md §DEC-027`):
- Versioned, publicly auditable configuration
- Changes require a quorum of actors at Майстер щабель or above
- Platform implements weights; community decides them
- Platform retains veto only over proposals that violate constitutional invariants

**DEC-027 is Proposed, not Decided. Implementation of any trust delta is blocked
until DEC-027 transitions to Decided.**

Weight changes apply **forward only** — the immutable ledger cannot be re-priced
retroactively.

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

## Remaining OPEN items

| ID | Question | Status |
|---|---|---|
| K3 | Literal keypair crypto vs domain abstraction for "parts / signatures." The slot-as-contract model leans toward signed parts on a contract aggregate — whether keypairs are literal cryptographic operations stays undecided. | Open |
| K4 | Online events have no physical Host anchor → a separate proof-of-participation mechanism is needed. **Only the physical-presence model is the working baseline.** Online deferred. | Deferred |
| K5 | Group class: for a class with multiple clients, is the presence-key per-client sub-act on one contract, or a single quorum? Each teacher↔client pair is likely its own trust sub-act; the slot contract holds many. | Open |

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

    subgraph W [Weight model — DEC-024 / DEC-027]
        WA[Base delta\nby act type] --> WM["× Multiplier M\nderived from act attributes"]
        WM --> WG["Community-governed\nDEC-027 Proposed → blocks implementation"]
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
