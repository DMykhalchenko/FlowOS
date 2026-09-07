# Teacher↔Student Relationship & Student Feed Blueprint

Trace ID: TRC-TEACHER-STUDENT-REL-001
Parent epic: #1079 (Acts & Proof of Participation — Teacher↔Student, GAP-3 + #452)
Status: Model settled (session 2026-06-16). Implementation not started.
Related:
- `docs/product/trust-mechanism-spec.md` (TRC-TRUST-MECH-SPEC-001) — RES-009 (relationship), telos, privacy
- `docs/product/trust-economy.md` (TRC-TRUST-ECONOMY-001) — 7 invariants, Privacy Model, Visibility/Ranking
- `docs/product/product-constitution.md` (TRC-CONSTITUTION-001) — Article I/II (no data-as-asset)
- `docs/product/human-first-model-spec.md` (TRC-HUMAN-FIRST-SPEC-001) — HF-1 facets, HF-3 capabilities
- `docs/product/role-spaces-ux.md` — spaces as lenses over one identity + trust + relationships
- `docs/architecture/domain/practitioner-first-blueprint.md` (TRC-PRACTITIONER-FIRST-001) — Practitioner facet, TrustLedger
- `docs/architecture/domain/scheduling-booking-blueprint.md` — slots, recurrence, instructor attribution
- Decisions: DEC-031, DEC-032, DEC-033, DEC-034, DEC-035 (`docs/domain/decision-log.md`)

This blueprint materialises the file named-but-unwritten in
`docs/product/trust-hardening-milestones.md` (M7) as
`practitioner-client-relationship-blueprint.md`. It answers: how a student
discovers their teachers' slots across studios, how a teacher retrieves their
students, and what role trust plays in this — grounded in the relationship graph,
not the opaque ledger.

---

## Purpose

Define the M7 backbone for the student feed and the teacher↔student relationship:

1. The platform-scoped directed relationship graph (RES-009).
2. The dual identity of both teacher and student (platform facet vs tenant-local
   record) and the single consent principle that binds them.
3. Slot↔teacher attribution that works for registered **and** unregistered teachers.
4. The student feed as a read contract — not an ad-hoc HTTP composition.
5. The (non-operational) role of trust in all of the above.

Out of scope here — designed in the sibling blueprint
`act-and-presence-blueprint.md` (TRC-ACT-PRESENCE-001, ADR-0012, DEC-039..044): the
act/occurrence/trust-signal taxonomy itself, the `IPresenceProof` port, nature-matched
edges, and the per-role ledger projection (#452). Weighted teacher→student endorsement
(Порука) remains deferred.

---

## 1. The keystone — platform identity claim

Everything platform-scoped reads `PlatformActorId` from the caller's claims.
Today `FlowOsUserClaimsPrincipalFactory` emits the tenant claim but **not**
`platform_actor_id` — so every platform read (including the existing practitioner
calendar) silently depends on a claim that is never populated.

- **Person ≡ `FlowOSUser` ≡ `PlatformActorId`** — already true in code
  (`FlowOSUser.Id == PlatformActorId.Value`). No new identity system.
- **Action:** emit `platform_actor_id` from `FlowOsUserClaimsPrincipalFactory`.
  This is the first task; it unblocks the relationship graph, the feed, and the
  already-shipped practitioner calendar.

---

## 2. Dual identity — teacher and student are symmetric

A studio must operate fully without the platform (single-studio-first), including
using teachers who are not registered on the platform. This forces a deliberate
duality, symmetric on both sides:

| | Tenant-local (studio operations) | Platform facet (trust actor) |
|---|---|---|
| **Teacher** | `StudioInstructor` (roster entry; may be unregistered) | `PractitionerProfile` + `TrustLedger` (when registered) |
| **Student** | `CRM.Client` (contact; may be unregistered) | `StudentProfile` (when registered) |

The link between the two halves is a single nullable field:
`LinkedActorId : PlatformActorId?`.

### The consent principle (DEC-032)

> A studio may **freely create** tenant-local records (`StudioInstructor`,
> `CRM.Client`). **Binding** a tenant-local record to a platform identity
> (`LinkedActorId`) **always requires the platform person's own consent** — never
> a unilateral studio action.
>
> - Teacher: consent = accepting a `StudioCollaboration`.
> - Student: consent = the student's own authenticated action (self-booking / claim).

This is anti-capture (RES-009) and no-data-as-asset (Article II) applied uniformly.
Cardinality is symmetric: one `PractitionerProfile` ↔ many `StudioInstructor`
(one per studio); one `StudentProfile` ↔ many `CRM.Client` (one per studio).

### Consequences for unregistered teachers

- A `StudioInstructor` with `LinkedActorId = null` is fully operational: it can be
  attached to slots, attendance, and the studio schedule.
- Trust/relationship/feed engage **only** when `LinkedActorId` is set. An
  unregistered teacher holds no ledger; teacher-edges and teacher↔student trust
  signals are dormant (trust-economy invariant 2 — acts require identified
  participants). Occurrence facts (attendance, host income) are still recorded.
- This is graceful degradation, not a gap: it gives an external teacher a concrete
  reason to register and claim their roster entry (portable reputation +
  relationship feed) — the practitioner-first / no-lock-in thesis as an on-ramp.

---

## 3. Slot↔teacher attribution (DEC-031)

Per `scheduling-booking-blueprint.md` (`ScheduleSlots.InstructorId`,
`RecurrenceGroupId?`):

- **`ScheduleSlot.InstructorId : StudioInstructorId?`** — a **tenant-local** FK to
  the studio roster. The slot stays a pure Host space-contract; the platform actor
  is one hop away on `StudioInstructor.LinkedActorId`. No platform identity is
  stored on the tenant slot directly.
- A separate `InstructorAssignment` aggregate is **not** introduced (rejected for
  simplicity). Its responsibilities map to:
  - "who teaches this slot" → `slot.InstructorId`;
  - substitution → change `slot.InstructorId` + emit `SlotInstructorChanged`;
  - "right to teach here" → authorization (Active `StudioCollaboration` +
    scheduling grant), not an aggregate.

### Who authors the schedule — Host-of-tenant unification

Per human-first HF-1 (Studio = a person who provides space; Host is a mode of the
Practitioner facet), "studio" and "teacher" are operationally the same: the Host
who owns a tenant. No platform-scoped slots, no second scheduling path.

- **Solo teacher**: registering provisions their own studio-tenant; they are
  `StudioOwner` there and roster themselves (`LinkedActorId = self`).
- **Teacher in another studio**: authors slots within that tenant via an Active
  `StudioCollaboration` + scheduling grant, scoped to slots they instruct.

The feed query is uniform regardless: find slots where
`slot.InstructorId → StudioInstructor.LinkedActorId == teacherActorId`.

---

## 4. The relationship graph (RES-009, DEC-033)

A new platform-scoped bounded context, **`Relationships`**, owns the directed
graph and the thin student facet. Rationale: the edge is symmetric between two
facets and belongs to neither the Practitioner context (practitioner-only) nor any
tenant; co-locating the thin `StudentProfile` with the graph avoids a near-empty
second module.

### Aggregate: `TeacherStudentRelationship` (IPlatformOwned, no TenantId)

- Two **independent** directed edges: `teacher → student` and `student → teacher`.
- Each side owns and severs its own outgoing edge.
- Edge target is **always a registered `PlatformActorId`** (an unregistered teacher
  has no source/target vertex — consistent with §2 and the feed scope).
- **Edge ≠ ledger** (RES-009): severing an edge never modifies trust history.
- Carries the in-product **channel-right** (the teacher may notify the student via
  `INotificationChannel`); the student controls the inbound edge and can revoke it.
  The right is a channel, **not** the student's contact data (Article II).

### Aggregate: `StudentProfile` (IPlatformOwned, no TenantId) — thin facet

- `ActorId`, `DisplayName`, `Status`. Symmetric with `PractitionerProfile`.
- Exists to (a) make the person addressable as a learner and (b) hold the display
  name a teacher may use — not contact data.
- Provisioned on registration / Student-facet activation (HF-1/HF-2).

### One graph, two lenses (role-spaces-ux)

`GetTeachersForStudent` and `GetStudentsForTeacher` are **two projections of the
one aggregate**, not two stores. A "space" is a lens on the same edges, per
`role-spaces-ux.md`.

| Command / Query | Actor | Notes |
|---|---|---|
| `EstablishStudentEdge` / `SeverStudentEdge` | Student | student → teacher |
| `EstablishTeacherEdge` / `SeverTeacherEdge` | Teacher | teacher → student |
| `GetTeachersForStudent(actorId)` | Student (self) | feed input |
| `GetStudentsForTeacher(actorId)` | Teacher (self) | "my students" |

**Establisher — DEC-119/DEC-123 (2026-09-05/07), shipped in #4953.** The table above
lists the commands; it does not by itself say who calls `EstablishTeacherEdge` in
practice, and two separate paths do, deliberately:

- **The student's own booking is the ordinary establisher.** A confirmed venue-less
  booking (`BookingConfirmed`, `TenantId is null`) authorizes the edge on its own —
  DEC-119 treats the booking itself as the student's consent (DEC-032), so
  `AddEventParticipantOnVenuelessBookingConfirmedHandler` opens the edge with no
  teacher action at all. This covers the common case (a student books a class).
- **`EstablishTeacherEdgeCommand` is the named exception**, for a relationship formed
  outside any booking — referral, an offline/walk-in-turned-platform student, a
  cross-studio contact found via Discover. Teacher-initiated, same aggregate
  contract, no consent gate beyond `Open()`'s own EDGE-001 self-edge guard (DEC-032
  does not reach this platform-to-platform edge — see DEC-123 for the full
  reasoning). `SeverTeacherEdgeCommand` is the teacher's own outgoing-edge removal,
  unconditional on either path.

---

## 5. "Students the teacher trusts" — relationship metadata, not trust (DEC-035)

Reviewed against the standards (`critic-lenses`, 2026-06-16). Findings:

- A list **derived from the trust ledger** is impossible (opaque subjects,
  DEC-022/029 — `TrustSubjectRef` must never join to a person) **and** would expose
  individual acts (trust-economy invariant 7).
- A list **shown to others** (e.g. in a public profile) violates invariant 7
  (individual acts not visible to others), invariant 2 (hearsay — a single actor's
  signal about another, consumed by third parties), and Article II.1/II.4
  (no data-as-asset; trust not made available to third parties).
- Therefore the **only constitutional form** is: a **private, teacher-space
  marking on the `teacher → student` edge** — relationship metadata, **not a Довіра
  signal**, **no public showcase, no trust weight**. Used at most for prioritised
  in-product notifications (the channel-right).

A **weighted** teacher→student endorsement is a teacher→student **Порука** — a new
mechanism (current Порука is studio→practitioner, deferred — DEC-020). It is
**out of M7** and would require its own DEC + community weight governance
(constitution Article III-B). Not built here.

---

## 6. Role of trust here — formative + structural, not operational (DEC-035)

Per the trust-mechanism-spec telos ("conscience, not efficiency"), trust is
deliberately stripped of operational leverage:

| Dimension | Role of trust in M7 |
|---|---|
| Operational (gating / ranking / unlocks) | **None — by design** (TrustRank removed) |
| Formative (mirror of constancy, earned reputation) | **Yes — the point** (trust ≠ mastery) |
| Structural (portability = breaks studio lock-in) | **Yes — the one hard lever** |

Consequences:
- The student feed is **relationship-driven, never trust-ranked**. No teacher trust
  score appears in discovery — injecting one would re-functionalise trust as a
  shopping signal, against the telos.
- Trust visible in M7 is **self-only** (`GetPractitionerTrustSummary` — balance,
  entry count) and **tier-free** (Щаблі removed — RES-007; the code's
  `TrustLedgerSummaryDto` is already tier-free).
- **Doc conflict flagged:** `practitioner-first-blueprint.md §8` lists
  `SearchPractitioners` as "Довіра-based ranking" — this contradicts the telos and
  this blueprint. Resolution (applied): discovery ranks by **relevance** (discipline /
  place / time / relationship), not by Довіра. The §8 line has been corrected.

---

## 7. The student feed — a read contract (DEC-034 companion)

The feed is a query/projection, not an aggregate. For the M7 first slice it is a
**synchronous orchestration over published query contracts** — the same pattern as
the existing practitioner calendar, but lifted out of the HTTP handler into an
explicit `StudentFeedQuery`. An event-fed read model is **not** introduced now;
promote only if fan-out latency demands it.

```
student(PlatformActorId, from claim)
  → GetTeachersForStudent(actorId)                 [Relationships]
  → GetActiveCollaborations(teacherActorIds)        [Practitioner]
  → slots in those tenants, filtered to
      slot.InstructorId → StudioInstructor.LinkedActorId ∈ teacherActorIds  [Scheduling]
  → (self-only) GetPractitionerTrustSummary          [Practitioner] — teacher's own space, NOT feed ranking
  → feed: { slot, teacher displayName, host studio, time }
```

Feed scope: **registered teachers only**. An unregistered teacher's slots are
visible solely in the tenant-local studio schedule, never in the cross-tenant feed.

### 7.1 The reverse direction — a studio's own audience sees its guest teachers (DEC-105)

§7 above is the *forward* leg: a student's followed-teacher feed. The *reverse* leg —
a studio's own audience seeing a guest teacher it hosts — is **not a new read model**:
it composes the same primitives already documented here.

- "The studio's audience" = the studio's `Relationships.FollowEdge` follower set
  (`FollowedRef.ForStudio(tenantId)`, ADR-0016) — symmetric to `FollowedRef.ForActor`
  above, and deliberately not CRM clients or bookings (DEC-105 — the same
  RES-009 reasoning §4 gives for the forward edge: the relationship is not the
  tenant's evidence to hold).
- A "guest teacher" is derived, not stored: a `StudioInstructor` whose
  `LinkedActorId` has an **Active** `StudioCollaboration` (DEC-032 consent) at that
  tenant — the same roster-link facts §8 and §13.6 already describe.
- `FollowedStudiosFeedSource` (Web composition root) already composes "for every
  studio I follow → every open slot at that studio" with no instructor filter, so a
  guest teacher's slots reach that audience today with **zero domain change**. See
  DEC-105 for the full decision record.
- **That slot card carries the teacher, not just the class** — `DiscoverySlotFeedItemDto`
  projects `InstructorDisplayName`, avatar and discipline element — so the studio's
  audience sees *who* is teaching. **DEC-108** closed the first of DEC-105's two open
  questions on that basis: no separate feed entry is added on `CollaborationActivated`,
  because the only row shape that could carry one would put a person the follower has
  **not** followed into «Обране», which is a follow lens and not a recommendation feed.
  The second question — whether a guest teacher should read as a *guest* on those cards —
  remains open.

---

## 8. Student↔tenant link — fix the existing defect (DEC-032 application)

The public self-booking endpoint `POST /public/{tenantSlug}/book/{slotId}` exists
and is authenticated, but currently does `new ClientId(Guid.Parse(userId))` —
naively equating the platform user id with a tenant `ClientId`. This is incorrect
(a `Client` is tenant-local; a user is platform).

- **Fix + lay the link in one move:** on authenticated booking, **resolve-or-create**
  a `CRM.Client` for `(tenant, PlatformActorId)` and set
  `Client.LinkedActorId = actorId` (the student's own action = consent). Use that
  `ClientId` for the booking.
- Building this now (product not launched) avoids accumulating unlinked bookings
  that would otherwise need a backfill once Epic #452 wires student trust acts.

---

## 9. Persistence impact

| Aggregate / field | Context / DbContext | Notes |
|---|---|---|
| `StudentProfile`, `TeacherStudentRelationship` | new `Relationships` (platform, no TenantId) | new DbContext + schema (mirror `PractitionerDbContext`) |
| `StudioInstructor` (+ `LinkedActorId?`) | Scheduling (tenant) | new tenant roster aggregate |
| `ScheduleSlot.InstructorId?`, `RecurrenceGroupId?` | Scheduling (tenant) | additive |
| `RecurringSchedule` | Scheduling (tenant) | thin recurrence template (see scheduling-booking-blueprint) |
| `CRM.Client.LinkedActorId?` | CRM (tenant) | additive |
| `TrustLedger` / summary | Practitioner (platform) | **no change** — already tier-free |

The design is **additive** — no migration rebuild required. (Folding the new
Scheduling tables into `InitialSchema` is optional cosmetics, not a design need.)

---

## 10. Implementation order (first vertical slice)

1. Emit `platform_actor_id` claim (keystone; also fixes practitioner calendar).
2. `StudioInstructor` roster + `ScheduleSlot.InstructorId` + slot query returning
   instructor attribution.
3. `RecurringSchedule` materialising concrete slots (see scheduling blueprint).
4. `Relationships` context: `TeacherStudentRelationship` + `StudentProfile` +
   establish/sever commands + `GetTeachersForStudent` / `GetStudentsForTeacher`.
5. `CRM.Client.LinkedActorId` + resolve-or-create on authenticated booking (fix §8).
6. `StudentFeedQuery` orchestration.

Deferred to Epic #452 (identity wiring above is the prerequisite, now in place):
act/occurrence/trust-signal taxonomy, per-role ledger projection, weighted
teacher→student Порука.

---

## 11. Known debt referenced (not introduced here)

Щаблі were removed (RES-007) but references remain in
`practitioner-first-blueprint.md` (`TrustTierLabel`, milestone events),
`practitioner-public-page-spec.md`, and the constitution Article III-B.2
"Майстер щабель" governance trigger. This blueprint **does not inherit**
`TrustTierLabel` / milestone concepts. Cleanup is tracked by #1152 / #1154 / #1155
and is **not a blocker** for M7.

---

## 12. Open questions

| Question | When to resolve |
|---|---|
| Edge auto-prompt: does attending a teacher's session prompt (never auto-create) a student→teacher edge? | Before relationship UX |
| Student-facet activation flow (self-serve; must NOT be a mastery/tier gate) | Before Student space UX (#1151) |
| Weighted teacher→student Порука — magnitude, governance | Post-M7, separate DEC + Article III-B |
| Per-role ledger projection (trust-as-teacher ≠ trust-as-student over one ledger) | Epic #452 |
| `SearchPractitioners` ranking correction (relevance, not Довіра) | **Done** — applied to practitioner-first-blueprint §8 |
| `TeacherStudentRelationship`: one root holding both edges vs two source-owned single-edge aggregates | Before Relationships scaffold (see §13) — **decided: two single-edge aggregates** |
| ~~Aura saturation = Довіра on public surfaces~~ — **resolved DEC-037**: element public; saturation/glow self or relationship-participants only; no public trust visualisation | Resolved 2026-06-16 |
| Student "Path" page (`StudentJourneyQuery`) — completed (cross-studio) × next (feed) | M7 impl task (§14.5) |

---

## 13. Events, errors, aggregate boundary, and review reconciliations

Added after the domain + architecture review (2026-06-16). These pin the
enforcement vocabulary and resolve cross-doc conflicts the reviews surfaced.

### 13.1 Domain events

| Event | Raised by | Consumers |
|---|---|---|
| `StudentProfileProvisioned` | `Relationships` | platform analytics |
| `StudentEdgeEstablished` / `StudentEdgeSevered` | `Relationships` (student) | feed, Notifications |
| `TeacherEdgeEstablished` / `TeacherEdgeSevered` | `Relationships` (teacher) | Notifications |
| `RelationshipChannelRevoked` | `Relationships` (student severs inbound) | **Notifications — must stop delivery** (the RES-009 privacy keystone) |
| `StudioInstructorAdded` | Scheduling | roster |
| `StudioInstructorLinked` | Scheduling (on consent — `LinkedActorId` set) | feed eligibility |
| `SlotInstructorChanged` | Scheduling (substitution) | calendar projection |
| `RecurringScheduleMaterialised` | Scheduling | calendar projection |

### 13.2 Typed errors (dot-namespaced, per AGENTS.md)

- `relationships.edge_target_not_registered` — edge target must be a registered `PlatformActorId` (§4).
- `relationships.cannot_sever_others_edge` — each side owns only its outgoing edge.
- `relationships.self_edge_forbidden` — an actor cannot edge themselves (EDGE-001 analogue).
- `relationships.consent_required` — binding `LinkedActorId` without the person's own action.
- `scheduling.instructor_not_on_roster` — `slot.InstructorId` must reference an existing `StudioInstructor`.

### 13.3 Aggregate boundary — directed edges

The two directed edges have **independent lifecycles** (each severed by its own
source). **Decided (2026-06-16): two single-edge aggregates** — one per direction,
each owned by its source actor — not one root holding both. This avoids a
lost-update on a single optimistic-concurrency token contended by two actors and
keeps each edge's authorization local to its owner. Governed by the forthcoming
ADR (DEC-033).

### 13.4 Privacy invariants (hard, enforce in implementation)

- The **"trusted-student" marking** lives **only** on the platform-scoped
  `teacher → student` edge and **must never be projected onto `CRM.Client`** or be
  readable by the studio/tenant — otherwise it re-enters as a tenant-side
  data-asset (Article II.4). It is **not** a Довіра signal and influences at most
  in-product notification ordering (channel delivery), never any ranking/trust input.
- The **channel-right** edge stores only the **grant** (+ revocation); delivery
  routes through the Notifications `INotificationChannel` contract. The edge must
  **never cache** the student's email/phone (Article II — no data-as-asset).
  **Persisted state shipped, delivery still unbuilt (#5329/DEC-124, 2026-09-07):**
  `TeacherStudentEdge.IsChannelOpen` now answers "does this teacher still have
  channel-right for this student?" — set `true` on `Open()`, flipped `false` by
  the idempotent `RevokeChannel()`, read by
  `GetTeachersWithOpenChannelForStudentAsync` and rendered live at `/me/settings`'s
  «Доступ вчителів» category (`TeacherChannelSettingsBody`) — the student's own
  RES-009 safety valve. `INotificationChannel` still has zero occurrences in
  `src/`, and no consumer of `TeacherEdgeEstablished`/`RelationshipChannelRevoked`
  exists anywhere (re-measured 2026-09-07): DEC-124 records why building one now
  would be the same disproportionate pipeline DEC-123 point 3 already rejected —
  no platform-scoped (`TenantId`-less) delivery channel exists for a narrower
  consumer to act through — and names the minimal contract a future consumer
  must honor instead.

### 13.5 Cross-module read discipline

- `StudentFeedQuery` lives in the **Web composition root** (mirroring
  `PractitionerScheduleEndpoints`), each leg calling only the owning module's
  **published Application query handler** — never a module→module reference.
- `LinkedActorId : PlatformActorId?` is persisted as a **nullable scalar `Guid?`
  column** with **no EF navigation / no cross-context FK** — resolution is via
  query contract, exactly as `PlatformActorId` is "the cross-context join key, never
  an FK navigation" (practitioner-first §11).
- `GetActiveCollaborations(teacherActorIds)` is a **published read contract** of the
  collaboration-owning context returning a platform-readable projection; the
  platform-scoped feed must **not** ORM-join tenant-scoped `StudioCollaboration`.

### 13.6 Reconciliation — `InstructorAssignment` retired (H1)

DEC-031 supersedes the `InstructorAssignment` **aggregate** from DEC-011 option C /
`practitioner-first-blueprint.md`. Its two responsibilities split: collaboration-
level "scheduling rights" → **authorization** (Active `StudioCollaboration` +
scheduling grant); slot-level attribution → **`StudioInstructor` roster +
`slot.InstructorId`** (which additionally supports unregistered teachers, which
`InstructorAssignment` could not). DEC-011 (status Open; `PractitionerProfile` is
already `IPlatformOwned` in code) is resolved by this direction, not reversed.
`practitioner-first-blueprint.md` InstructorAssignment references carry a
deprecation pointer to this blueprint.

### 13.7 Follow-ups required in the implementing PR(s)

- Register `Relationships` in `docs/domain/bounded-contexts.md` (done here) and
  `docs/domain/context-map.md`; add the module to the Architecture-test allow-list.
- Add `StudioInstructor` roster ownership under Scheduling in `module-boundaries.md`.
- Register the new `RelationshipsDbContext` in `MigrationSmokeTests` at scaffold
  (known fresh-migrate gap).
- **Recommended ADR:** the `Relationships` platform context + its DbContext +
  the `LinkedActorId`-as-join-key (not-FK) rule (high architectural impact per the
  decision-log Operating Rules).
- `platform_actor_id` claim: materialised into the auth cookie at sign-in — verify
  on a fresh login; add a claims regression test (existing sessions won't carry it
  until re-issue).

---

## 14. Presentation model — spaces & view-models (DEC-036)

Tying the domain to the interface. Per `role-spaces-ux.md`, a **space is a lens
over one identity + trust + relationships**, not a separate account or store. Each
surface is a **projection** of the same substrate; the anti-conflict guarantee is
the **negative contract** — what a surface must never expose.

### 14.1 Space → view-model → contract → negative contract

| Space (facet) | Persona / device | Primary action | Source query contract | View-model exposes | **Must NOT expose** |
|---|---|---|---|---|---|
| **Student** (`/app`, new) | student / iPhone-first | find a slot of my teacher | `StudentFeedQuery` ← `GetTeachersForStudent` × slots × roster | slot, teacher displayName, host studio, time | teacher's trust score (DEC-035 — discovery is not trust-ranked); contact data |
| **Teacher** (`/practitioner/*`) | practitioner / tablet-laptop | run students & schedule | `GetStudentsForTeacher`; self trust summary | "my students" (displayName), private "trusted" marking, **own** trust (balance/count, **tier-free**) | the **student's** trust/balance; any public "trusted" showcase; tier/Щабель |
| **Host/Studio** (`/admin/*`) | host / tablet-laptop | roster + schedule | roster CRUD, `RecurringSchedule`, slots | `StudioInstructor` (incl. unregistered), slots, recurrence | the private "trusted" marking (platform-edge only — never projected to tenant) |
| **Public** (`/p/{slug}`) | guest / mobile | view practitioner & book | public profile + slots | name, disciplines, bio, upcoming slots | **numeric Довіра balance / "TrustScore" / tier** (removed — §14.3) |

One `PlatformActorId`, one ledger, one graph. `GetStudentsForTeacher` and
`GetTeachersForStudent` are two projections of the same edge — no "two truths".

### 14.2 Rationale (frontend-ux Step 1, per space)

- **Student `/app`** — iPhone-first; primary = browse my teachers' upcoming slots;
  feed is single-column, slot card → book. Relationship-driven, never a trust
  leaderboard.
- **Teacher `/practitioner/*`** — tablet/laptop, must not break mobile; primary =
  manage students/schedule; "my students" list with an optional private trusted
  marking; own trust is a self-reflection summary (mirror of constancy), not a score
  shown to anyone.
- **Host `/admin/*`** — existing admin shell; roster (incl. unregistered
  instructors) + recurrence authoring.
- **Public `/p/{slug}`** — mobile guest; primary = book; no trust number.

### 14.3 Trust display rule (UI) — aligned to model

- **Self-only, tier-free.** Trust (balance, entry count) is shown to the owner only
  on `/practitioner/trust`; no tier label (Щаблі removed, RES-007).
- **Removed from the public profile:** the numeric `Trust.Balance` / "TrustScore"
  badge on `/p/{slug}` is removed (Privacy Model: numeric balance not visible to
  others; DEC-035: trust not a discovery signal). `PublicPractitionerProfileDto`
  drops the trust field.
- **Never in discovery / feed.** No teacher trust appears in the student feed or
  search ranking.
- Updated specs: `archetypes.md §3.2` (tier-trust badge deprecated),
  `practitioner-public-page-spec.md` (trust-signal boundary).

### 14.4 Deferred to follow-up tasks (not this design)

- Top-level **space switcher** (Student/Teacher/Host) in `MainLayout` — canon-open
  in `role-spaces-ux.md`; separate task. This blueprint fixes the view-models; the
  switcher is its own UI task.
- Code fixes: remove the public trust badge + DTO field; build the Student feed
  page (`/app`); "my students" + private trusted-marking surface. Each carries its
  own frontend-ux rationale + screenshots + checklist per the skill.

### 14.5 Student main page — "Шлях" (the Path)

The student-space main surface (`/app`) is framed as a **path**, not a flat list:
the traversed trail behind, the next step ahead. On-brand — the product is about
practice and **constancy over time**, and a trail of kept sessions visualises exactly
that.

- **Behind — the traversed path:** completed sessions as a trail (history). Source:
  Booking/Attendance, **cross-studio**, resolved via `CRM.Client.LinkedActorId == my
  PlatformActorId` (DEC-032). This is *why* the student link matters — the path is
  stitched from many studios into one line.
- **Ahead — the next step:** upcoming slots of my teachers. Source: `StudentFeedQuery`
  (relationship-driven). Primary action = book the next session (thumb zone, mobile).
- **View-model:** `StudentJourneyQuery → { completed: [...], next: [...] }` — two
  projections, both **self-only**.

**Negative contract / constitutional guardrails (hard):**
- **Not a mastery ladder / levels / XP.** Щаблі removed (RES-007); trust ≠ mastery.
  A "stage" is a *descriptive count* of kept sessions (constancy), never a rank or
  ascending tier.
- **No streak-pressure / engagement mechanics** (Article II.6 — no dark patterns).
  A calm reflective record, not a "don't break your streak" loop.
- **No trust score; no comparison to other students.** Self-only.
- **Cold-start:** a new student with no edges/history → "next step" falls back to
  relevance discovery + an invitation to connect with a teacher; the empty state is
  an invitation, not a void.

### 14.6 Aura / background gradient (element-driven) — separate epic + open conflict

The page background behind the avatar is the **"aura"** from
`discipline-taxonomy.md` §The aura: the person's elements blend into a soft aura that
bleeds into the page background. It is **not** derived from the avatar image. Drivers:
- **Element** (у-сін cluster → muted colour family, from the person's disciplines —
  element names/glyphs never shown, colours only);
- **Saturation = f(Довіра within discipline)** (recognition);
- **Glow / aura intensity = f(repetitions)** (practice). Static, derived (invariants 1/6).

Dependencies: the Media capability (avatar) and a **discipline tag on
`TrustLedgerEntry`** for per-discipline Довіра/repetition attribution
(discipline-taxonomy OPEN #3). This is a **separate epic**, noted here for coherence.

**✅ RESOLVED (DEC-037, 2026-06-16) — no public visualisation of the trust system.**
- **Element** channel (discipline colour family) — pure taxonomy, not trust → **may
  be public** (this is the only public aura channel).
- **Saturation = Довіра (recognition)** — the trust channel → visible **self-only or
  to relationship participants** (the explicit teacher↔student edge counterpart);
  **never public.** When shown to a participant it stays aggregated (colour, not a
  number) and never exposes raw entries (invariant 7).
- **Glow = repetitions (practice)** — also ledger-derived intensity → defaults to the
  same self/participants treatment as saturation. (May be relaxed to a public
  *activity* signal only by a separate explicit decision — not assumed.)

Firm principle (general, beyond the aura): **no surface renders a public visualisation
of the Довіра/trust system** — not as a number, badge, colour intensity, ranking, or
any derived visual. Trust is self-only or relationship-gated; discovery is by relevance.
