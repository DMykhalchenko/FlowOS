# Trust Ledger Blueprint — M6 Довіра Foundation (GAP-1/2)

Trace ID: TRC-TRUST-LEDGER-001
Status: Domain blueprint for milestone **M6 — Довіра Foundation**. Maps gap-map GAP-1
(act → ledger → balance) + GAP-2 (weights + DEC-027). Load-bearing: CRITICAL.
Irreversible: HIGH (the ledger is immutable once live — invariant 6). Go-live gated by
Gate G0 (market-thesis validation). Every M6 implementation task derives from this doc;
per the gap-map, `spec → domain unit tests → invariant checks → integration` before go-live.
Related (read directly, not from memory):
- docs/product/trust-mechanism-spec.md (TRC-TRUST-MECH-SPEC-001) — current-truth mechanism
- docs/product/constitutional-mechanism-gap-map.md — GAP-1, GAP-2 and their Next-action notes
- docs/product/trust-economy.md — the 7 constitutional invariants (the criterion this is checked against)
- docs/product/trust-hardening-milestones.md (TRC-TRUST-HARDENING-MILESTONES-001) — M6 scope, Gate G0
- docs/architecture/domain/practitioner-first-blueprint.md (TRC-PRACTITIONER-FIRST-001) — ledger lives in Practitioner context, IPlatformOwned
- docs/domain/decision-log.md — DEC-017, DEC-022, DEC-023, DEC-024, DEC-027

---

## Critical pre-finding: M6 hardens drifted code, it does not build greenfield

A `TrustLedger` aggregate **already exists** at
`src/Modules/Practitioner/FlowOS.Modules.Practitioner.Domain/TrustLedger/`. It was authored
before RES-007 (trust ≠ mastery), the DEC-027 finalisation, and DEC-022 (opaque IDs) were
consolidated into current-truth. It **violates current-truth in four ways**. Because the
ledger is immutable once live, shipping the current code to production poisons the wall —
so correcting this drift **is the primary scope of M6**, and it must happen before any real
act is recorded (G0 gates go-live; the table presumably holds no production entries yet —
verify, see Open Q4).

| # | Existing code | Current-truth conflict | Irreversibility |
|---|---|---|---|
| **D1** | `TrustMilestone` (Намір→Учень→Практик→Майстер→Наставник) embedded in the aggregate; `RecordAct` calls a milestone-threshold check; `MilestoneReached` event raised | **Щаблі is REMOVED (RES-007 / GAP-5)** — a mastery ladder living inside the trust ledger, the exact trust≠mastery conflation the constitution forbids. `MilestoneReached` also breaks **invariant 3**: the *system* emits a trust-state transition as its own act. | HIGH — milestone rows + events accumulate; removing post-live is a breaking migration |
| **D2** | `TrustActWeights.Placeholder()` ships non-neutral thresholds (10/50/200/500) keyed by `TrustMilestone`; entries store raw participant GUIDs | DEC-027 requires **neutral M = 1.0** with values in **versioned config under CODEOWNERS**, never a code-baked default; DEC-022 requires **opaque** subject/actor IDs as a first-class contract | HIGH — IDs and deltas are permanent ledger facts |
| **D3** | `RecordAct(..., decimal baseDelta, decimal multiplier, ...)` takes the delta **from the caller** | DEC-024/DEC-027: `base_delta` and `M` must be **resolved from governed config keyed by act type**, never caller-supplied. A caller-supplied delta is an ungoverned weight that bypasses the entire weight-governance mechanism | HIGH |
| **D4** | `RecordAct` requires `participants ≥ 2` and signaller ∈ participants | **Correct** for invariant 2 — keep. But M6 must keep *only* this shared-act guard and **not** model edges, slots, presence, or roles (that is M7). | n/a |

The neutral phase is the only chance to lay these foundations cleanly. M6's implementation
tasks rewrite the existing aggregate (remove milestones, replace `RecordAct`, retire
`Placeholder`, introduce opaque subject refs + weight versioning) before go-live.

---

## 1. Bounded context placement

**Module: `Practitioner` (existing).** The aggregate already lives here and
practitioner-first-blueprint (TRC-PRACTITIONER-FIRST-001) is canonical that it does. Do not
create a new module.

**Tenancy boundary — the load-bearing decision.** Trust *signals* arise from tenant-scoped
acts (a session in a studio is `ITenantOwned`), but the trust *delta* and its ledger entry
are **platform-scoped**:

- The ledger is **`IPlatformOwned`**, keyed by `PlatformActorId`, persisted with **no
  `TenantId`** — a person's Довіра follows them across every studio (trust-economy.md). This
  is already true in code; preserve it.
- The act record crosses the tenant→platform seam as a **domain event / explicit append
  contract carrying only opaque platform actor IDs** — never a `TenantId`, never an ORM
  navigation. `PlatformDbContext` and any `TenantDbContext` are never joined.
- **M6 boundary discipline:** M6 owns the *receiving* contract (append-entry on a recorded
  act) but **not the emitting act aggregate** (slot/session/presence = M7). Until M7 exists
  the append is driven by tests only — no production caller (Open Q3).

`TrustLedger` and `PractitionerProfile` are sibling aggregates in the same context, sharing
the actor key but with separate consistency boundaries — correct as-is.

## 2. Aggregate root

**One root: `TrustLedger`, one instance per `PlatformActorId`** (the existing unique index
`ix_trust_ledgers_actor_id` enforces this).

- The consistency boundary is *one actor's complete history*, because the transactional
  invariant is **non-negative derived balance** (invariant 5) — a function of all of that
  actor's entries.
- `TrustLedgerEntry` is an **entity inside** the aggregate (owned, append-only collection),
  never its own root, never queried/mutated standalone.
- **Cross-actor acts are N appends to N separate ledgers, not one shared aggregate.** A shared
  aggregate spanning actors would recreate the N×N transitive coupling TrustRank removal
  exists to kill, and would break the per-actor balance boundary.
- **Щаблі / milestones removed from the aggregate entirely (D1).** The aggregate becomes
  purely *append entry* + *derive balance* — no state machine, no `CurrentMilestone` field.

Deferred (not this aggregate, not M6): act/presence/slot, trust edges, per-role projection
(M7); multiplier activation beyond 1.0 (needs community); crypto proof (later K3 impl).

**Not this aggregate, ever: MASTERY (DEC-077).** The per-discipline practice counter behind the avatar
aura lives in its own `DisciplineMastery` aggregate — a platform-scoped sibling here in Practitioner,
not a projection over these entries. Two structural reasons, both worth stating because deriving it
from the ledger is the obvious-looking design: RES-007 forbids merging mastery and trust in one
mechanism (this is what Щаблі/D1 was), and the mastery producer is a **background** consumer of a
sealed occurrence, which §6's `trust.system_actor_prohibited` forbids from appending here at all.
DEC-050's *saturation* half (saturation = Довіра, derived from these entries) is unaffected and stands;
only its *glow* half moved.

## 3. Entities and value objects

```
TrustLedger  (aggregate root, IPlatformOwned)
 ├─ TrustLedgerId   : readonly record struct (Guid)                       [exists]
 ├─ ActorId         : PlatformActorId (BuildingBlocks)                    [exists]
 ├─ SignedSum       : decimal — DERIVED: Σ EffectiveDelta, MAY be negative [exists · keep · never persisted · DEC-079: the carry — the floor (Balance) stops at 0, SignedSum keeps descending underneath it]
 ├─ Balance         : decimal — DERIVED: Math.Max(0, SignedSum)           [exists · keep · never persisted]
 ├─ EntryCount      : int (publicly-safe aggregate)                       [exists · keep]
 └─ _entries        : List<TrustLedgerEntry>  (append-only)               [exists · keep]

TrustLedgerEntry  (entity within aggregate; sealed record — immutability at type level)
 ├─ TrustLedgerEntryId : readonly record struct (Guid)                    [exists]
 ├─ ActType            : TrustActType (enum)                              [exists · prune M7 values]
 ├─ BaseDelta          : decimal — RESOLVED FROM CONFIG, not caller       [change: source — D3]
 ├─ Multiplier         : decimal — NEUTRAL 1.0 in M6                      [change: must be 1.0 — D2]
 ├─ EffectiveDelta     : decimal — Math.Max(0, BaseDelta × Multiplier)    [exists · keep · invariant 5]
 ├─ Subjects           : IReadOnlyList<TrustSubjectRef>  (opaque, DEC-022) [change from raw GUID]
 ├─ Signaller          : TrustSubjectRef (opaque)                         [change]
 ├─ OccurredAt         : DateTimeOffset                                   [exists]
 ├─ WeightVersion      : WeightConfigVersion  (NEW — pins pricing config) [add before go-live]
 ├─ DisciplineName     : string? — optional per-discipline tag, name only [NEW — DEC-050; cluster at read time]
 ├─ Role               : ActRole? (Host|Teacher|Student)                  [NEW — DEC-041; per-role projection §7]
 └─ EdgeKind           : TrustEdgeKind? (Knowledge|Space)                 [NEW — DEC-041; nature-matched edge]

Value objects (readonly record struct):
 • TrustDelta          (decimal Value)   — signed additive base
 • TrustMultiplier     (decimal Value)   — M6: only Neutral() = 1.0 is constructible
 • WeightConfigVersion (string Value)    — e.g. "neutral-v1"; pins per-entry pricing
 • TrustSubjectRef     (Guid Opaque)     — DEC-022 opaque actor reference
 • TrustActType        : enum            — pruned to neutral-phase acts (taxonomy = #452/M7)
```

- **`TrustSubjectRef` / opaque ID (DEC-022).** `PlatformActorId` is already a PII-free UUID,
  so it technically satisfies "opaque" — but make opacity a **first-class typed contract** so
  anonymisation is a single typed sentinel swap and no future code can assume the value joins
  to a person row. Cheapest to introduce now. (Identity vs derived id = Open Q1.)
- **`WeightVersion` per entry** is the structural guarantee of DEC-027 forward-only pricing:
  each entry permanently records which config priced it, so historical entries are *provably*
  never re-priced when multipliers later activate. Without it, "forward-only" is an
  unenforceable promise. Add before go-live (irreversible to add cleanly later).
- **`TrustMultiplier` unconstructible except `Neutral()` in M6** — makes "neutral 1.0 until
  community" a compile-time guarantee, not a config value an operator can fat-finger. That
  guarantee holds only on the **write** path: `TrustLedgerEntry.Multiplier` is a plain `decimal`
  persisted per entry, and EF rehydrates a record's properties directly — it does not route
  through `TrustMultiplier` or any other constructor on read. A hand-edited row (direct SQL, a
  restored backup, a future migration) reads back with `Multiplier != 1.0` and nothing objects.
  **Ruled deliberate, not guarded (#4055):** the append-time invariant (`AppendActEntry` rejects
  `multiplier.Value != 1.0m`, `trust.multiplier_not_neutral`) is what DEC-027 actually promises —
  that no code path can *write* a non-neutral value while pre-community. A read-side check would
  guard against **out-of-band data mutation**, which is a data-integrity concern (the same class
  as a hand-edited `EffectiveDelta` or a hand-inserted row bypassing `AppendActEntry` entirely),
  not a domain invariant the aggregate itself can enforce — `TrustLedgerEntry` has no behaviour on
  load to refuse with, only a materialization step EF owns. If that class of risk needs a guard,
  it belongs where the other structural guards for this ledger already live (a reflection-based
  architecture test or a query-time assertion), not on the entity — revisit if a real edit path to
  the ledger table is ever added.
- **Prune `TrustActType`** to values appendable in the neutral phase without M7 machinery;
  keep the enum minimal and additive. Never delete a value once any entry references it
  (immutability). Full act taxonomy is Epic #452 (M7).

## 4. Commands and queries (contract only — no handlers)

CQRS-separated; commands mutate via the aggregate, queries never touch domain logic.

**Commands**

| Command | Purpose | Vs existing |
|---|---|---|
| `OpenTrustLedgerCommand(PlatformActorId)` | Idempotent ledger creation | Exists, keep. Rejects duplicate → `trust.ledger_already_exists`. |
| `AppendActEntryCommand(PlatformActorId actor, TrustActType actType, TrustSubjectRef signaller, IReadOnlyList<TrustSubjectRef> subjects, WeightConfigVersion weightVersion)` | Append one immutable entry for a recorded act | **Replaces `RecordActCommand`.** Caller supplies no delta/multiplier; the handler resolves `base_delta` from versioned config by `actType` and forces neutral `M = 1.0`. Fixes D3. |

**Queries** (both self-only — invariant 7)

| Query | Returns |
|---|---|
| `GetTrustLedgerQuery(PlatformActorId)` | Derived balance + `SignedSum` + `EntryCount` (no raw entries) |
| `GetTrustLedgerEntriesQuery(PlatformActorId)` | Full entry list — owner-only surface |
| `GetTrustByRoleQuery(PlatformActorId)` | Per-role projection (DEC-041, §7) |
| `ExportTrustHistoryQuery(PlatformActorId)` | DEC-089 portable rollup export (#4360) — `ActorRef` (opaque `TrustSubjectRef.Opaque`, never `PlatformActorId` directly, so a future derived-pseudonym scheme doesn't force a breaking format change), `ExportedAt`, `EntryCount`, `SignedSum`, `Balance`, and `byActType`/`byWeightVersion`/`byDiscipline` rollups — never raw entries. Unsigned; platform export-signing is a separate deferred task (#4361). |

No milestone/tier query (Щаблі removed). No public balance query — public discovery signals
are out of M6 scope.

## 5. Domain events (sealed record)

| Event | Raised when | Status |
|---|---|---|
| `TrustLedgerOpened(TrustLedgerId, PlatformActorId, DateTimeOffset)` | Ledger created | NEW (optional; analytics only) |
| `ActEntryAppended(TrustLedgerId, TrustLedgerEntryId, PlatformActorId actor, TrustDelta effectiveDelta, WeightConfigVersion, DateTimeOffset occurredAt)` | Entry appended | **Replaces `ActRecorded`.** Carries `WeightVersion`; carries **no** other party's `TrustSubjectRef` (privacy). |
| ~~`MilestoneReached`~~ | — | **REMOVE (D1)** — Щаблі removed, and a system-emitted trust transition violates invariant 3. |

Events accumulate on the root's `DomainEvents` collection (exists) and dispatch after
persistence. `ActEntryAppended` is raised **only** as a consequence of a participant-initiated
append — never by a background job (invariant 3).

## 6. Invariants and typed errors

Each maps to a dot-namespaced `InvalidOperationException` key (prefix `trust.`) and to the
trust-economy invariant it enforces.

| Invariant (M6) | Error key | Trust-economy inv. | Enforced |
|---|---|---|---|
| Append-only / immutable entries | *(structural — no mutators; EF `OwnsMany`; migration policy: no UPDATE/DELETE on `trust_ledger_entries`)* | **6** | aggregate + DB |
| Balance derived, never stored | *(structural — computed property; no balance column; `b.Ignore`)* | **6** / DEC-017 | aggregate + EF |
| Signaller must be a participant | `trust.signaller_must_be_participant` | **2** / DEC-023 | `AppendActEntry` |
| Shared act ≥ 2 distinct subjects | `trust.shared_act_requires_two_participants` | **2** / DEC-023 | `AppendActEntry` |
| System is not an actor (no automated append) | `trust.system_actor_prohibited` | **3** / DEC-023 / DEC-080 | app guard **at the request boundary**, never on the handler: append needs a human signaller, never a system/background principal. Binds the *principal*, so principal-less seed fixtures are out of scope, not allowlisted (DEC-080) |
| Non-negative balance (floor 0) | *(structural — `Balance = Math.Max(0m, SignedSum)`)* | **5** / DEC-079 | **aggregate, never the entry** |
| No decay / no background mutation | *(structural — single mutator; arch test forbids background callers)* | **1** + RES-007 (trust≠mastery ⇒ no decay) | aggregate + arch test |
| Opaque subject IDs only | `trust.subject_must_be_opaque` | DEC-022 (supports 6/7) | `TrustSubjectRef` |
| Neutral M = 1.0 pre-community | `trust.multiplier_not_neutral` | DEC-027 (supports 2/3) | `TrustMultiplier.Neutral()` only; append rejects M≠1.0 |
| Forward-only weighting | *(structural — `WeightVersion` frozen per entry; no re-price path)* | DEC-027 / **6** | entry + absence of re-price command |
| Base delta from governed config | `trust.weight_not_configured_for_act` | DEC-024/DEC-027 | handler config lookup |
| Non-convertibility (no balance→money) | *(structural — no such method; arch test)* | **4** / DEC-019 | absence + arch test |
| Ledger uniqueness per actor | `trust.ledger_already_exists` / `trust.ledger_not_found` | (operational) | open/append |

Existing keys `trust.multiplier_cannot_be_zero` and the `trust.weights_thresholds_required`
family belong to the milestone-threshold (D1) and caller-multiplier (D3) models — removed.

## 7. Tenant rules

| Element | Scope | Enforcement |
|---|---|---|
| `TrustLedger` aggregate | **Platform** (`IPlatformOwned`, no `TenantId`) | `PlatformScopeInvariantTests`; `PlatformDbContext` has no `TenantId` |
| `TrustLedgerEntry` | **Platform** (owned by ledger) | platform tables; subjects are `TrustSubjectRef`, never tenant-linked |
| Weight configuration | **Platform**, versioned, CODEOWNERS-governed | outside the aggregate (§8); not tenant-overridable — a tenant cannot set its own trust weights (would break cross-studio comparability + invariant 2) |
| Inbound act record | tenant-scoped at source, platform at sink | crosses via event/contract with opaque actor IDs only; contexts never joined |

Tenant/security DoD: a tenant admin cannot read another actor's ledger (invariant 7); no
`TenantId` ever appears on ledger or entry; the append contract rejects `TenantId`-bearing input.

## 8. Weight configuration

DEC-027 + GAP-2: `base_delta` and `M` are **community-governed configuration**, not aggregate
state and not code constants.

- **Location (DEC-030 A — implemented):** the versioned config file `config/trust/weights.neutral-v1.json`,
  covered by a **CODEOWNERS** entry (`config/trust/`) so changes route through governance.
  `JsonTrustWeightConfig` (Application/Trust) parses it; `PractitionerInfrastructureExtensions`
  loads it read-only at startup from `AppContext.BaseDirectory/config/trust/`. The drifted
  domain-layer `TrustActWeights.Placeholder()` was **removed** (#1095) — config does not belong in
  the domain, and it encoded non-neutral milestone thresholds (doubly wrong post-RES-007).
- **Shape:** `{ weightVersion: "neutral-v1", baseDelta: { <TrustActType>: decimal }, multiplier: 1.0 }`.
  Every entry pins the `weightVersion` it was priced under (§3). Platform-level only — **not**
  tenant-overridable (§7): `ITrustWeightConfig` is a platform singleton with no tenant parameter.
- **Neutral now:** loaded read-only at startup; the handler resolves `base_delta(actType)` and forces
  `M = Neutral()` — the config's `multiplier` is ignored in M6, so 1.0 is the source of truth.
- **Neutral does not mean positive-only (DEC-078).** The four reflection act types are configured as
  symmetric pairs, `±1`: equal magnitude with opposite sign is the *absence* of a value judgment, which
  is what DEC-027 means by neutral. Configuring only the positive half is not the cautious option — it
  is a stronger claim (that a broken act weighs nothing while a kept one weighs 1), and it made the
  ledger one-directional for as long as it stood. An act type may still be left **unconfigured** when
  it has no symmetric twin — `LateCancellation`, `NoShow`, `ModuleAbandonedWithoutNotice` — because
  there the magnitude genuinely is a community call; the append then raises
  `trust.weight_not_configured_for_act` and nothing is written.
- **Activation protocol — explicit deferral, not a procedure.** `docs/product/trust-hardening-milestones.md`
  tracks "Multiplier activation" in its Deferred backlog (not a numbered milestone): it unblocks on
  the named signal **"a community exists to govern them"**, the same trigger the Governance Transfer
  node (M9) depends on. Nothing in that backlog entry, nor here, specifies *who* publishes a version,
  how one is ratified, or what the migration step is — those are a governance-task design (quorum,
  civic-org entity) that has not happened yet, so a procedure cannot be written today without inventing
  the governance body it presupposes. What is fixed, and does not wait on that design: pricing applies
  **forward only** — a new `weightVersion` prices only entries appended after it is published; existing
  entries keep their frozen `WeightVersion` (§3) and are never re-priced by any code path. That
  constraint is structural (no re-price command exists) and is asserted by `TrustLedgerGuardTests`
  (#4055); the CODEOWNERS governance link on the config itself is asserted separately by
  `TrustWeightConfigGovernanceGuardTests` (#4055). The publish/ratify/migrate procedure itself is
  owed once the Governance Transfer trigger (M9) is designed, not before.

---

## Irreversibility flags (hard to reverse once live)

1. **Opaque-ID shape (`TrustSubjectRef`)** — anonymisation and any future crypto-signature
   layer depend on it; decide before the first real entry (Open Q1).
2. **`WeightVersion` on the entry** — omitting it now makes forward-only enforcement a later
   migration; add before go-live.
3. **Removing Щаблі from the aggregate (D1)** — must precede any persisted milestone row/event;
   afterwards it is a breaking ledger migration.
4. **Config-resolved vs caller-supplied delta (D3)** — one act with a caller-supplied delta is
   an ungoverned weight permanently in the immutable ledger; fix before any real append.
5. **No persisted balance column** — already correct (structural); never add one.

## Open questions (need a DEC or governance/human call before implementation)

1. **Opaque-ID derivation (DEC-022).** Is `TrustSubjectRef.Opaque == PlatformActorId.Value`, or
   a separately-derived opaque id (per-ledger pseudonym)? Identity is simplest and already
   PII-free; a derived id strengthens anonymisation + a future crypto layer. **Needs a DEC** —
   irreversible once entries exist.
2. **Weight-config location + CODEOWNERS rule.** Repo path, format (JSON vs typed config), exact
   CODEOWNERS entry; confirm the replacement for the retired `TrustActWeights.Placeholder()`.
   **Governance call.**
3. **How an act record reaches the ledger before M7.** M6 owns the append contract but not the
   emitting act aggregate (slot/presence = M7). Recommend: define contract + handler, drive from
   tests, **no production caller** until M7. Confirm acceptable for M6 DoD.
4. **Disposition of the drifted code (D1–D3).** Confirm M6 rewrites the existing aggregate via a
   clean migration **before** go-live, and **verify no real entries exist** (G0 gates go-live).
5. **`TrustActType` taxonomy for M6.** Which enum values are valid to append in the neutral phase
   vs inert-until-M7? Full taxonomy = Epic #452 (M7). Values can never be deleted once referenced.
   **Resolved for the four reflection types (DEC-078, #2743):** `KnowledgeStrengthened` /
   `KnowledgeWeakened` / `SpaceStrengthened` / `SpaceWeakened` are confirmed as the intended taxonomy
   and are live, priced `±1`. What the ruling turned on, and what is now binding on every surface that
   renders this signal: it reads as **"did this person hold what they undertook to hold"** — the
   knowledge, or the space — and never as *"was the class good"*. That distinction is what keeps the
   signal admissible under RES-007 (trust ≠ mastery); reworded as a quality rating it would be mastery,
   and would not belong in this ledger with any sign. The remaining values stay open.
6. **Anonymisation sentinel mechanics (DEC-022 procedure).** Is the erasure/sentinel-swap
   procedure in M6 scope or deferred to a compliance milestone? Recommend: design the typed swap
   point in M6, implement the procedure later.

---

## Target model

```mermaid
flowchart TD
    subgraph APP ["Application layer (M6 owns the receiving contract)"]
        AC["AppendActEntryCommand<br/>(actor, actType, signaller, subjects, weightVersion)"]
        WC["Weight config (versioned · CODEOWNERS)<br/>base_delta(actType) · M = 1.0 neutral"]
        AC -->|resolve base_delta, force M=1.0| WC
    end

    subgraph AGG ["TrustLedger aggregate — IPlatformOwned, 1 per PlatformActorId"]
        TL["TrustLedger<br/>SignedSum = Σ EffectiveDelta (self-only) · Balance = max(0, SignedSum)<br/>both DERIVED, never stored"]
        EN["TrustLedgerEntry (sealed record · append-only)<br/>BaseDelta · Multiplier=1.0 · EffectiveDelta=Δ×M (MAY be negative)<br/>Subjects: TrustSubjectRef[] (opaque) · WeightVersion"]
        TL -->|owns, append-only| EN
    end

    AC -->|AppendActEntry| TL
    TL -.raises after persistence.-> EV["ActEntryAppended<br/>(no MilestoneReached — D1 removed)"]

    subgraph GUARD ["Invariants"]
        I2["inv 2 — signaller ∈ subjects; ≥2 distinct"]
        I3["inv 3 — no system actor; human signaller only"]
        I6["inv 6 — immutable, append-only, balance derived"]
        I5["inv 5 — Balance floored at 0 (aggregate);<br/>below it the sum is CARRIED, not absorbed (DEC-079)"]
        D22["DEC-022 — opaque TrustSubjectRef"]
        D27["DEC-027 — M=1.0; WeightVersion forward-only"]
    end

    TL -.checked against.-> GUARD

    subgraph SEAM ["tenant → platform seam (M7 emits; M6 receives)"]
        ACT["Recorded act (tenant-scoped, M7)<br/>slot · presence · edges"]
        ACT -->|event w/ opaque IDs only · no TenantId| AC
    end
```

---

## Decomposition note (these become M6 leaf tasks under Epic #1078)

This blueprint resolves into roughly these implementation tasks (to be planned after it lands,
respecting `spec → tests → invariants`):

1. **Remove Щаблі from the ledger (D1)** — delete `TrustMilestone`, milestone-threshold check,
   and `MilestoneReached`; migration before go-live.
2. **Replace `RecordAct` with `AppendActEntry` (D3)** — config-resolved delta; drop caller delta/multiplier.
3. **Introduce `TrustSubjectRef` opaque IDs (D2/DEC-022)** + entry persistence change.
4. **Add `WeightVersion` + `TrustMultiplier.Neutral()`-only (DEC-027)**; retire `TrustActWeights.Placeholder()`.
5. **Externalise weight config** under CODEOWNERS; handler resolution.
6. **Invariant + tenant-isolation test suite** mapping each row of §6 to a test.
7. **Resolve Open Q1–Q6 into DECs** where flagged (some are governance calls, not code).

Cross-linked from `docs/product/trust-hardening-milestones.md` → M6.
