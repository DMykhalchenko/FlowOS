# Act & Proof-of-Participation Blueprint

Trace ID: TRC-ACT-PRESENCE-001
Parent epic: #1079 (Acts & Proof of Participation — occurrence proof, act taxonomy, Teacher↔Student, GAP-3 + #452)
Status: Model settled (session 2026-06-16). Implementation not started.
Related:
- `docs/product/trust-mechanism-spec.md` (TRC-TRUST-MECH-SPEC-001) — RES-005 (shared act / occurrence proof), RES-003 (no duration), EDGE-001 (role-in-act, no student↔student), K3/K5
- `docs/product/constitutional-mechanism-gap-map.md` — GAP-3 (shared-act / occurrence proof); DEC-023 (no automated trust-act)
- `docs/product/trust-economy.md` (TRC-TRUST-ECONOMY-001) — 7 invariants (no system subjectivity, privacy by default)
- `docs/product/product-constitution.md` (TRC-CONSTITUTION-001) — Article II (no data-as-asset)
- `docs/architecture/domain/trust-ledger-blueprint.md` (TRC-TRUST-LEDGER-001) — M6 ledger; tenant→platform seam; DEC-017/022/027/029
- `docs/architecture/domain/practitioner-client-relationship-blueprint.md` (TRC-TEACHER-STUDENT-REL-001) — sibling M7 design; edge ≠ ledger; DEC-031..035
- `docs/architecture/domain/scheduling-booking-blueprint.md` (TRC-BOOKING-BACKEND-001) — slot/booking/attendance model the act extends
- Decisions: DEC-039, DEC-040, DEC-041, DEC-042, DEC-043, DEC-044 (`docs/domain/decision-log.md`); ADR-0012 (`docs/adr/0012-act-and-presence-proof.md`)

This blueprint materialises the file named-but-unwritten in
`docs/product/trust-hardening-milestones.md` (M7) as
`act-and-presence-blueprint.md`. It is the sibling of the already-landed
`practitioner-client-relationship-blueprint.md` and completes the second M7 design
gate. It answers: how a real gathering is recorded as an act, how occurrence is
proven without the system becoming a judge, and how trust may then move only along
nature-matched edges — the structural anti-gaming and anti-capture defenses made
concrete.

---

## Purpose

Define the M7 act/occurrence/presence-proof model:

1. The slot read as a **pre-signed contract** — a missing part is a recorded
   non-fulfilment of a known contract, not a mystery failure.
2. The `ActOccurrence` aggregate and the `IPresenceProof` domain port — first
   implementation = mutual human confirmation with the Host as witness anchor.
3. The role-in-act rule, walk-in commit-on-presence, and group-class edge counting.
4. **Nature-matched trust edges only** — student↔teacher, student↔host, teacher↔host;
   the hard **no student↔student** anti-gaming invariant.
5. Presence-key ≠ quality verdict: occurrence recorded; trust movement separate,
   optional, per-participant.
6. The per-role ledger projection (#452): trust-as-teacher ≠ trust-as-student over
   one M6 ledger, without splitting it.

Out of scope: the relationship graph and student feed (sibling blueprint
TRC-TEACHER-STUDENT-REL-001); the M6 ledger internals (TRC-TRUST-LEDGER-001); the
crypto presence-proof implementation (deferred optional impl — §4).

---

## 1. Bounded context placement

The `ActOccurrence` aggregate and the `IPresenceProof` port live in the **existing
tenant-scoped `Attendance` context, extended — not a new module** (DEC-039).

- The act is a **tenant-scoped physical event**: it happens inside a studio, on a
  tenant `ScheduleSlot`, recorded by the Host whose income accounting it is. It is
  `ITenantOwned`. That rules out the platform-scoped `Practitioner` (ledger) and
  `Relationships` (edges) contexts.
- `Attendance` already owns "actual participation tracking" / `AttendanceRecord`.
  The occurrence proof **is** the constitutional successor of `AttendanceRecord` —
  the same "did the body show up" fact, hardened into a presence-key over a
  multi-role contract. Extending `Attendance` avoids spawning a near-empty module
  (the same reasoning DEC-033 used to fold `StudentProfile` into `Relationships`).
- The slot itself is **not** re-homed: `ScheduleSlot` stays in `Scheduling`
  (DEC-031). "Slot = pre-signed contract" is a *reading* of the existing slot, not a
  new aggregate (§2).

### Context map (edges)

| From → To | Mechanism | Rule |
|---|---|---|
| `Scheduling.ScheduleSlot` → `Attendance.ActOccurrence` | occurrence references `SlotId` (tenant-local) | one occurrence per slot; the slot's `InstructorId`/`StudioInstructor.LinkedActorId` + confirmed `Booking` set seed the contract's named parts |
| `Attendance.ActOccurrence` → `Practitioner.TrustLedger` (M6) | domain event `TrustSignalIssued` carrying only opaque `TrustSubjectRef` + edge-kind + correlation id, **no `TenantId`** | the tenant→platform seam (trust-ledger-blueprint §1/§7); Attendance emits, M6's append receives; the two `DbContext`s are never ORM-joined |
| `Attendance.ActOccurrence` → `Relationships` | **read-only edge-eligibility** lookup for routing | the occurrence never creates relationship edges — edge ≠ occurrence ≠ ledger |
| `Attendance` ← `Booking`/`Scheduling` | consumes `BookingCreated`, `ClassScheduled` (existing) | unchanged |

A dedicated `Acts` context was considered and rejected: the act is the hardening of
attendance, co-located with the income-accounting fact the Host already records
there; a separate module would split one physical fact across two stores (DEC-039;
revisit only if Architecture review prefers an explicit `Acts` context — Open
question §12.1).

---

## 2. Slot = pre-signed contract

The slot is **not re-modelled** — it is *read as* a pre-signed contract authored by
the Host at slot creation. The existing `Scheduling.ScheduleSlot` (DEC-031) already
carries every part the contract needs:

| Contract part (RES-005) | Existing slot field | Authored / committed |
|---|---|---|
| **Host part** — space on stated conditions | `slot.TenantId` (Host-of-tenant) + `Capacity` | at slot creation; the contract exists the moment the slot is published |
| **Teacher part** — named teacher-slot | `slot.InstructorId → StudioInstructor` (`LinkedActorId?`) | named at creation; *signed* on arrival |
| **Student parts** — named participant-slots | confirmed `Booking` set + walk-in additions | declared at booking; *signed* on recorded presence |

What the Host commits at creation is the space, conditions, named teacher-slot, and
capacity — a contract with named (or to-be-named) participant-slots. This closes the
spec's OPEN-K2 ("pre-defined contract").

**A missing participant = recorded non-fulfilment of a known contract**, not a
key-assembly mystery. When the occurrence is sealed and a contracted part never
assembled, that is a typed fact on the occurrence (`PartNotFulfilled`). A no-show
teacher records `PartNotFulfilled` against that role; affected participants
*may* optionally move trust. The system records the contract fact; it never
auto-penalises (invariant 3 / DEC-023).

**Reconciliation with `scheduling-booking-blueprint.md` — extend, do not supersede**
(DEC-040). The slot lifecycle (Draft→Published→Cancelled), capacity, booking,
waitlist, and the legacy `AttendanceRecord` are untouched. The act model adds a
projection layer over the same slot + bookings and supersedes only the
*constitutional reading* of `AttendanceRecord`: a single-row Present/NoShow per
booking is replaced by a multi-role `ActOccurrence` whose per-role presence-key
carries the occurrence fact. The legacy `AttendanceMarked` → Memberships
visit-consumption event is preserved (occurrence sealing republishes it), so
Memberships/Gamification consumers are unaffected.

---

## 3. Aggregate & value objects

**Aggregate root: `ActOccurrence` (Attendance context, `ITenantOwned`).** One
occurrence per `ScheduleSlot`. The consistency boundary is *one physical gathering
and all its role-signatures* — presence-key assembly and the role-in-act
independence invariant (EDGE-001) must be transactional, which forces a single root.

```
ActOccurrence  (aggregate root, ITenantOwned)
 ├─ ActOccurrenceId   : readonly record struct (Guid)
 ├─ TenantId          : TenantId                                   [ITenantOwned]
 ├─ SlotId            : ScheduleSlotId          (the pre-signed contract)
 ├─ Status            : OccurrenceStatus enum   (Open → Sealed)
 ├─ SealedAt          : DateTimeOffset?
 └─ _parts            : List<ParticipantPart>   (role signatures — owned collection)

ParticipantPart  (entity within the aggregate)
 ├─ ParticipantPartId : readonly record struct (Guid)
 ├─ Role              : ActRole enum            (Host | Teacher | Student)
 ├─ Subject           : TrustSubjectRef         (opaque, DEC-029; DEC-057 discriminated Kind)
 ├─ Fulfilment        : PartFulfilment enum     (Pending | Present | NotFulfilled)
 ├─ CommitKind        : CommitKind enum         (Booked | WalkIn | HostAnchor)
 └─ RecordedBy        : TrustSubjectRef         (witness anchor — who laid this part)

Value objects (readonly record struct):
 • PresenceKey        — asserts "all required roles present, held by distinct
                        subjects"; computed from _parts, never stored mutable
 • TrustSubjectRef    — structurally identical to Practitioner/M6's own (DEC-029 identity-wrapped
                        opaque id), defined locally to avoid a cross-module dependency. DEC-057
                        widened it to a discriminated (Kind, Guid): `From(PlatformActorId)` (the
                        original shape) or `From(TenantId, ClientId)` — a tenant-local surrogate
                        for a CRM client with no linked platform account. `IsPlatformRooted` reads
                        Kind off the VO; a surrogate counts for presence-key assembly but is
                        excluded from trust-edge eligibility and `IssueTrustSignal` (§12.5).
 • ActRole            : enum { Host, Teacher, Student }
 • OccurrenceStatus   : enum { Open, Sealed }
 • PartFulfilment     : enum { Pending, Present, NotFulfilled }
 • CommitKind         : enum { Booked, WalkIn, HostAnchor }
```

Invariants enforced inside the root (full list §10):

- **Role-in-act / one person = one role (EDGE-001):** adding a part rejects a
  `Subject` already holding a *different* role in this occurrence →
  `act.subject_already_holds_role`. This is the structural guard that a witness
  cannot witness their own participation.
- **Presence-key assembles only with distinct subjects per required role** —
  self-confirmation collapse is impossible at the type level.
- **Seal is terminal & idempotent** — `Seal()` transitions Open→Sealed once; re-seal
  is a no-op; parts immutable thereafter.
- **No duration / no partiality (RES-003)** — no arrival/departure timestamps, no
  "partial" fulfilment; `Present` is binary.

**Walk-in commit-on-presence (EDGE-001):** `AddWalkInPresence(subject,
recordedBy: Host)` adds a `ParticipantPart{ Role=Student, CommitKind=WalkIn,
Fulfilment=Present }` with no prior `Booking` and no Намір stage. The two-stage
Intent→Commitment collapses to Commitment-on-arrival; no "broken Намір" is possible.
It is the Host's act, the Host's income — constitutionally clean.

---

## 4. The `IPresenceProof` domain port

The port answers exactly one question — *did the required, distinct-subject parts
assemble, i.e. did the act occur?* It is the swappable K3 abstraction; the domain
holds the interface, infrastructure holds implementations.

```
IPresenceProof          (Attendance.Domain — zero infrastructure dependency)
  PresenceProofResult TryAssemble(ActOccurrence occurrence);
  // returns Assembled | NotFulfilled(roles[]); pure over the occurrence's parts.
  // NEVER asserts quality, NEVER emits a trust delta (OPEN-K1 held).
```

**First implementation — `MutualConfirmationPresenceProof`** (the simplest that
passes the edge tests; DEC-043):

- Participants confirm each other; the **Host is the witness anchor** when the Host
  is an independent subject (distinct from Teacher and Student per EDGE-001).
- **Host-anchor independence rule:** the Host-anchor part is valid only if
  `Host.Subject ∉ {other roles' subjects}`. "A person cannot witness their own
  participation" is enforced by the §3 role-uniqueness invariant.
- **Dead-phone test (survives):** the Host records a participant present
  (`CommitKind=HostAnchor`) with no participant device — the Host-anchor part alone
  satisfies the role; device codes are never the required link.
- **Combined-roles test, Host==Teacher (survives):** one subject wearing two hats
  cannot occupy two required roles; the presence-key simply does not assemble from a
  single subject, and the missing role's witness must come from a distinct subject
  (the student's mutual confirmation, or a co-teacher). This is the intended
  anti-gaming behaviour, not a failure.

**Crypto = optional later impl of the same port (deferred).** If proof must survive
leaving the platform, a `SignatureAggregationPresenceProof` implements
`IPresenceProof`: each participant signs "I participated in act X" with their own
key; the proof is a set of signatures from *specific, identified* participants.
**Never Shamir** — recorded so it is not revisited: (1) there is no secret to
reconstruct — this is proof-of-participation, not secret-sharing; (2) no dealer / no
pre-known secret; (3) a K-of-N threshold makes shares interchangeable and anonymous,
but trust moves between *named* people — the opposite requirement; (4) shares are
forwardable to an absentee, so Shamir does not prove physical presence.
Identity-preserving signature aggregation (multi-sig / threshold that retains who
signed) is the only crypto direction.

---

## 5. Group class

A group class = **one Host + one Teacher + N students = N acts sharing two of the
three contributions** (K5). It is modelled as **one `ActOccurrence` with N student
parts sharing the single Host part and single Teacher part** — not N aggregates. One
slot → one occurrence; the "N acts" are the N `{student_i, Host, Teacher}` triples
*read out of* the part set.

Edge-counting rule (computed at `Seal()`):

```
for each present Student part p:
    eligible(student_p ↔ Teacher)   // knowledge edge — up to N
    eligible(student_p ↔ Host)      // space edge      — up to N
emit-once-per-occurrence:
    eligible(Teacher ↔ Host)        // space/partnership edge — EXACTLY ONE
```

A 12-student class yields up to 12 student↔teacher + 12 student↔host eligibilities
and **exactly one** teacher↔host eligibility per session. The teacher↔host edge is
keyed by `(occurrenceId, Teacher.Subject, Host.Subject)` so a second student
presence cannot re-emit it. Students never become eligible toward each other (§6).

---

## 6. Nature-matched trust edges & presence-key ≠ quality verdict

The **only** edges a sealed occurrence may make eligible, nature-matched per RES-005:

| Edge | Nature | Per-occurrence cardinality |
|---|---|---|
| Student ↔ Teacher | **knowledge** (was the practice real / valuable) | one per present student |
| Student ↔ Host | **space** (clean, safe, conditions honoured) | one per present student |
| Teacher ↔ Host | **space / honest partnership** | **exactly one** (§5) |
| ~~Student ↔ Student~~ | — | **NONE — hard anti-gaming invariant (EDGE-001 / K5)** |

**No student↔student edge from co-attendance — the load-bearing market-thesis
defense (DEC-042).** Co-present students were in an act with the Host and Teacher,
*not with each other* — neither taught nor hosted the other. Allowing it would
recreate the transitive N×N trust inflation that the TrustRank removal exists to
kill. Enforced as `act.student_student_edge_forbidden` at **two** points (defense in
depth): the edge-eligibility computation at `Seal()` structurally cannot pair two
`Role=Student` subjects, and the M6 append contract rejects any `TrustSignalIssued`
whose signaller and subject are both students of the same occurrence. The Host also
**never** moves the teacher↔student knowledge edge (spec §Host-witness; invariants
2/3).

**Presence-key ≠ quality verdict (OPEN-K1, held; DEC-044):**

- **Occurrence recorded** (`OccurrenceSealed`) and **trust movement**
  (`TrustSignalIssued`) are two separate, sequential facts. The first is the binary
  occurrence proof (the system records a fact). The second is **optional,
  per-participant, per-edge** (a participant expresses a value).
- Presence in the assembled key grants **eligibility** to issue a signal along a
  nature-matched edge. Withholding the signal → no delta; the M6 ledger is unaffected.
- A no-show becomes a recorded *fact* (`PartNotFulfilled`), never an evaluation.
- This split is constitutional: conflating occurrence with trust-movement would make
  the system a judge (trust-economy invariant 3 / DEC-023).

---

## 7. Per-role ledger projection (#452)

Trust-as-teacher ≠ trust-as-student over **one** ledger — *without splitting the
ledger*. The M6 `TrustLedger` is one immutable append-only store per
`PlatformActorId` (trust-ledger-blueprint §2). The per-role distinction is a
**read-side projection**, never a second ledger:

- Each `TrustLedgerEntry` carries the **role the subject held in the originating
  act** and the nature-matched **edge kind** (knowledge | space) as non-PII
  attributes alongside the existing act-type. This is a **forward-only additive
  field** on the entry, decided in the neutral phase before any real entry exists
  (DEC-041) — the same irreversibility discipline as DEC-029. The single ledger is
  not split; balance derivation stays `Math.Max(0, Σ EffectiveDelta)`.
- The projection `GetTrustByRoleQuery(PlatformActorId)` reads the one ledger and
  groups entries by role/edge-kind to surface "trust earned as teacher" vs "as
  student" vs "as host" — **self-only** (trust-economy invariant 7; DEC-035). It is
  a read model; it owns no state and never mutates the aggregate.
- Constitutional fit: one person, one identity, one ledger; role is a *lens* on
  entries — the same "spaces are lenses, not stores" principle DEC-036 applied to the
  UI.

The aura epic (DEC-037) will want a per-*discipline* attribute on the entry too. The
role/edge-kind attribute (DEC-041) and a future discipline tag are independent
additive entry fields; both should be decided together before go-live to avoid two
breaking immutable-entry migrations (Open question §12.4).

---

## 8. Commands & queries (contract only — no handlers)

Commands (Attendance context):

| Command | Purpose |
|---|---|
| `OpenActOccurrenceCommand(SlotId)` | Materialise the occurrence from the pre-signed contract (Host part laid). Idempotent per slot → `act.occurrence_already_open`. |
| `RecordTeacherPresentCommand(ActOccurrenceId, TrustSubjectRef teacher, TrustSubjectRef recordedBy)` | Teacher part added on arrival. |
| `RecordStudentPresentCommand(ActOccurrenceId, TrustSubjectRef student, TrustSubjectRef recordedBy, CommitKind)` | Booked student or walk-in present part. |
| `RecordPartNotFulfilledCommand(ActOccurrenceId, ActRole role, TrustSubjectRef subject)` | Record a contract non-fulfilment fact. |
| `SealActOccurrenceCommand(ActOccurrenceId)` | **Host-initiated (DEC-059, entry point 1).** Run `IPresenceProof`, freeze parts, emit `OccurrenceSealed` + per-edge eligibilities, republish `AttendanceMarked`. Throws `act.cannot_seal_with_pending_parts` if any part is still `Pending`. |
| `TimeoutSealActOccurrenceCommand(ActOccurrenceId)` | **System-issued (DEC-059, entry point 2)** — `OccurrenceTimeoutService` only, after slot end-time + 24h grace. Decomposed transactionally: every `Pending` part → `NotFulfilled` (a recorded fact, never a trust evaluation — invariant 3), then seals. Which command ran *is* the "sealed by system" audit signal — no separate flag on the command. |
| `IssueTrustSignalCommand(ActOccurrenceId, TrustSubjectRef signaller, TrustSubjectRef subject, ActRole edgeKind, TrustSentiment sentiment)` | Optional per-participant directional signal → drives M6 append via `TrustSignalIssued`. Rejects non-nature-matched / student↔student. Accepted only inside the **24h reflection window** from `SealedAt` (`ActOccurrence.ReflectionWindow`); the issued edge is **persisted** and deduped — **one signal per (signaller, subject, edge)**. |

Queries:

| Query | Returns |
|---|---|
| `GetActOccurrenceQuery(ActOccurrenceId)` | Occurrence + parts (admin/Host roster view, tenant-scoped). |
| `GetOccurrenceEligibilitiesQuery(ActOccurrenceId, TrustSubjectRef self)` | Signals *this* participant may still issue (self-only). |
| `GetOccurrencesAwaitingReflectionQuery(TrustSubjectRef self, DateTimeOffset now)` | **Reflection inbox (self-only):** sealed acts where `self` was present, the 24h window is still open, and at least one edge is unsignalled — with the pending `(subject, edgeKind)` edges. Self-participation is filtered in SQL; per-edge eligibility/dedup decided by the aggregate. |
| `GetTrustByRoleQuery(PlatformActorId)` | **Platform self-only** per-role projection over the M6 ledger (#452, §7). |

No quality/score query is exposed; no public occurrence surface (constitutional —
DEC-037).

---

## 9. Domain events & typed errors

Domain events (`sealed record`, raised on `ActOccurrence.DomainEvents`, dispatched
after persistence):

| Event | Raised when | Consumers |
|---|---|---|
| `ActOccurrenceOpened(ActOccurrenceId, SlotId, TenantId, DateTimeOffset)` | occurrence materialised | analytics |
| `ParticipantMarkedPresent(ActOccurrenceId, ActRole, TrustSubjectRef subject, CommitKind, DateTimeOffset)` | a part assembled | roster projection |
| `PartNotFulfilled(ActOccurrenceId, ActRole, TrustSubjectRef subject, DateTimeOffset)` | contract non-fulfilment recorded | affected-participant prompt (optional) |
| `OccurrenceSealed(ActOccurrenceId, SlotId, TenantId, bool presenceKeyAssembled, DateTimeOffset)` | seal | Memberships (republishes `AttendanceMarked`), Gamification |
| `TrustEdgeEligibilityRaised(ActOccurrenceId, TrustSubjectRef from, TrustSubjectRef to, ActRole edgeKind)` | per nature-matched edge at seal | enables `IssueTrustSignal` UI |
| `TrustSignalIssued(occurrenceCorrelationId, TrustSubjectRef signaller, TrustSubjectRef subject, ActRole edgeKind, TrustSentiment sentiment, DateTimeOffset occurredAtUtc)` | participant issues an optional directional signal (within the 24h window) | **M6 `Practitioner` ledger** (the tenant→platform seam — opaque IDs only, no `TenantId`; the consumer maps `(edgeKind, sentiment)` → act-type) |

Events carry **only opaque `TrustSubjectRef`** across the platform seam
(DEC-022/029); never `TenantId`, never a person-joinable key. `TrustSignalIssued` is
the *only* event crossing into M6 and is *always* participant-initiated, never
background (invariant 3 / DEC-023).

Typed errors (`InvalidOperationException`, dot-namespaced, prefix `act.`):

| Key | Invariant guarded |
|---|---|
| `act.subject_already_holds_role` | role-in-act / one-person-one-role (EDGE-001) |
| `act.role_already_taken` | a single-occupant role (Host/Teacher) already filled |
| `act.student_student_edge_forbidden` | **no student↔student edge** (EDGE-001 / K5) |
| `act.edge_nature_mismatch` | signal on an edge not matching its nature (e.g. Host on a knowledge edge) |
| `act.occurrence_not_sealed` | issuing a signal (or a post-seal self-attest, join or walk-in corroboration) before the act is sealed; formerly `act.presence_key_not_assembled` for the signal, which named the DEC-043 key rule although no key is evaluated there (#8664) |
| `act.occurrence_already_sealed` | mutation after seal |
| `act.occurrence_already_open` | duplicate occurrence per slot |
| `act.cannot_seal_with_pending_parts` | seal attempted while a part is still `Pending` (DEC-059) — the caller must resolve every part first, or use `TimeoutSealActOccurrenceCommand`, which resolves them to `NotFulfilled` before sealing |
| `act.occurrence_not_found` | seal/timeout-seal on an occurrence id that doesn't exist for the tenant |
| `act.signaller_not_participant` | optional signal from a non-participant signaller |
| `act.trust_signal_to_self` | a signal toward oneself |
| `act.trust_edge_dormant` | a signal on an edge that still sleeps (neither end corroborated) |
| `act.subject_not_participant` | signal aimed at a subject who was not a present participant |
| `act.subject_not_platform_registered` | DEC-057 — signal aimed at a tenant-local surrogate subject (`IsPlatformRooted = false`); no platform account to move trust toward |
| `act.reflection_window_closed` | signal issued after the reflection window (48 h from `ExpectedEndAt`, #3089) |
| `act.trust_signal_already_issued` | duplicate signal on an already-signalled (signaller, subject, edge) |

---

## 10. Invariants & tenant/platform-scope rules

Hard invariants (enforced in `ActOccurrence` / `IPresenceProof`):

1. **One person = one role per occurrence** (EDGE-001) — distinct subjects per role;
   witness ≠ participant.
2. **Presence-key assembles only with distinct subjects** across the required roles
   (no self-confirmation collapse).
3. **No student↔student edge** ever emitted (EDGE-001 / K5) — enforced at edge
   computation *and* re-checked at the M6 append seam.
4. **Nature-matched edges only** — student↔teacher = knowledge; student↔host &
   teacher↔host = space; the Host never moves the teacher↔student knowledge edge.
5. **Teacher↔Host edge eligibility = exactly one per occurrence**, regardless of N
   students (§5).
6. **Occurrence ≠ trust-movement** — sealing records a fact; signals are optional,
   per-participant, withholdable (OPEN-K1).
7. **No duration / no partiality** — presence is binary; no arrival/departure
   timestamps (RES-003).
8. **No system-as-actor** — every `TrustSignalIssued` is participant-initiated; no
   background job emits a delta (invariant 3 / DEC-023).
9. **Seal is terminal + idempotent**; parts immutable after seal.
10. **Walk-in is commit-on-presence** — no broken-Намір penalty possible (EDGE-001).

Tenant vs platform scope:

| Element | Scope | Why |
|---|---|---|
| `ActOccurrence`, `ParticipantPart` | **Tenant** (`ITenantOwned`) | the act physically happens in a studio; Host income accounting is tenant-scoped |
| `ScheduleSlot` (the contract) | **Tenant** (`ITenantOwned`) | unchanged (DEC-031) |
| `IPresenceProof` implementations | tenant-scoped operation | read one tenant's occurrence |
| Nature-matched signals as ledger entries | **Platform** (M6 `TrustLedger`, `IPlatformOwned`) | a person's Довіра follows them across studios |
| `TrustSubjectRef` on every part/event | **opaque, platform-portable** | DEC-022/029 — never person-joinable, never tenant-linked |
| Per-role projection (`GetTrustByRoleQuery`) | **Platform, self-only** | reads the platform ledger; invariant 7 / DEC-035 |

**Critical seam invariant:** occurrence (tenant) and ledger entry (platform) are
joined **only** by `TrustSignalIssued` carrying opaque IDs — the tenant and platform
`DbContext`s are never ORM-joined (trust-ledger-blueprint §1). The relationship edge
(Relationships), the occurrence (Attendance), and the ledger entry (Practitioner)
are **three independent stores** — edge ≠ occurrence ≠ ledger: severing an edge or
anonymising a subject never rewrites occurrence or ledger history.

---

## 11. Implementation order (first vertical slice)

Sequenced; each step is a leaf task under #1079 (drafted on approval — not this
design task):

1. `ActOccurrence` aggregate + `ParticipantPart` + `PresenceKey`/`ActRole` VOs;
   role-in-act and distinct-subject invariants; `Open`/`MarkPresent`/`Seal`.
2. `IPresenceProof` port + `MutualConfirmationPresenceProof` (Host-anchor + mutual
   confirmation); dead-phone and combined-roles tests.
3. Slot-as-contract wiring: open an occurrence from a `ScheduleSlot` + its bookings;
   `PartNotFulfilled` recording; republish `AttendanceMarked` on seal.
4. Nature-matched edge eligibility at seal (incl. group-class once-per-session
   teacher↔host); anti-gaming `student↔student` guard with tests.
5. Optional `IssueTrustSignalCommand` → `TrustSignalIssued` → M6 append; the
   DEC-041 role/edge-kind attribute added to the M6 entry in the same neutral-phase
   window.
6. Per-role projection `GetTrustByRoleQuery` (#452), self-only.

Tests are mandatory before each PR (AGENTS.md): anti-gaming edge tests (no
student↔student; group-class edge counts; role-in-act independence), non-fulfilment
recording, dead-phone / combined-roles presence-proof, and the tenant/platform-scope
seam. New `Attendance` aggregates must be registered in `MigrationSmokeTests` (known
fresh-migrate gap).

---

## 12. Open questions — resolved (#1298)

All §12 questions are resolved. Decisions recorded in `docs/domain/decision-log.md`.

1. **`Acts` vs extended `Attendance` (§1).** → DEC-039: fold into `Attendance`; no new module.
2. **`AttendanceRecord` disposition.** → DEC-040: `ActOccurrence` supersedes binary `AttendanceRecord`
   semantics; `AttendanceMarked` preserved via republish on seal. DEC-040 left the entity's own fate as
   an open Next Action; DEC-145 (#6110) closed it: frozen, read-only legacy archive — no new writer,
   not deleted (GDPR export backfill still reads pre-cutover rows).
3. **M6→M7 append seam.** → DEC-056: M7 is the sole first production caller of `AppendActEntry`.
   DEC-041 role attribute must be in entry schema before any occurrence is sealed.
4. **Coordinate DEC-041 + DEC-037 entry schema.** → Sub-question open inside DEC-041; must land in
   same migration window (blueprint §12.4 tracked there).
5. **Walk-in with `LinkedActorId = null` cannot block sealing.** → DEC-057: mint a tenant-local
   surrogate `TrustSubjectRef` from `CRM.ClientId` (`IsPlatformRooted = false`); presence assembles
   normally; `TrustEdgeEligibilityRaised` suppressed for surrogate subjects; sealing never blocked.
6. **Dormant teacher↔host edge + registration on-ramp.** → DEC-058: graceful degradation confirmed
   (symmetric to DEC-057); on-ramp is forward-only — `InstructorActorLinked` event signals registration;
   past sealed occurrences remain dormant permanently (no retroactive activation).
7. **`SealActOccurrenceCommand` trigger.** → DEC-059: Host-initiated (authorized) + background
   `OccurrenceTimeoutService` (24h grace) issues `TimeoutSealActOccurrenceCommand` which resolves
   Pending→`NotFulfilled` then seals in one transaction. New invariant: `Seal()` throws
   `act.cannot_seal_with_pending_parts` if any part is still Pending. `TrustEdgeEligibilityRaised`
   only for `Present` parts — timeout-set `NotFulfilled` parts never generate eligibility.

---

## 13. Decisions recorded

| DEC | Decision |
|---|---|
| DEC-039 | Act/occurrence ownership: extend tenant-scoped `Attendance`; no new module. |
| DEC-040 | `ActOccurrence` supersedes the binary `AttendanceRecord` *semantics*; the slot/booking model is untouched; `AttendanceMarked` preserved via republish on seal. |
| DEC-041 | Per-role/edge-kind attribute on the M6 `TrustLedgerEntry` (#452) — forward-only, additive, before go-live; the single ledger is **not** split (read-side projection). |
| DEC-042 | No student↔student edge is a hard, structurally-enforced anti-gaming invariant, checked at edge-eligibility computation **and** the M6 append seam. |
| DEC-043 | `IPresenceProof` first impl = mutual human confirmation + independent Host-anchor; crypto (signature aggregation, never Shamir) is a deferred optional impl of the same port. |
| DEC-044 | Occurrence (fact) and trust-signal (value) are two separate sequential events; the signal is optional / per-participant / per-edge — presence-key ≠ quality verdict. |
| DEC-056 | M7 is the sole first production caller of `AppendActEntry` / `TrustSignalIssued`; DEC-041 role attribute must land before any M7 occurrence is sealed. |
| DEC-057 | Walk-in with `LinkedActorId = null` → tenant-local surrogate `TrustSubjectRef` (`IsPlatformRooted = false`); sealing never blocked; eligibility and signal suppressed for surrogates. |
| DEC-058 | Dormant teacher↔host eligibility when teacher unregistered; forward-only on-ramp via `InstructorActorLinked`; no retroactive activation of sealed occurrences. |
| DEC-059 | Host-initiated seal + `OccurrenceTimeoutService` (24h grace) via `TimeoutSealActOccurrenceCommand`; new invariant `act.cannot_seal_with_pending_parts`; eligibility only for `Present` parts. **Implemented #2277** — the timeout window is measured from a new `ActOccurrence.OpenedAt` (self-contained within Attendance) rather than Scheduling's slot end-time, and `Pending` parts are populated by a new `ExpectPart` method that no production caller uses yet (roster pre-population — #2278). |
| DEC-145 | `AttendanceRecord` disposition (deferred by DEC-040's Next Action) closed: frozen, read-only legacy archive — no new production writer (would resurrect a second live model for one fact, contra DEC-039/040); not deleted (GDPR export backfill of pre-cutover rows has no `ActOccurrence` equivalent). Registry coverage needs no change — `AttendanceOccurrenceEmptinessProbe` already covers the live model. |

Governed by ADR-0012 (`docs/adr/0012-act-and-presence-proof.md`).
