# Practitioner-First Domain Blueprint

Trace ID: TRC-PRACTITIONER-FIRST-001
Parent epic: #452
Related: TRC-MISSION-001, TRC-TRUST-ECONOMY-001, TRC-VISION-001
Decisions resolved: DEC-011, DEC-013, DEC-017–DEC-026

---

## Purpose

Define the Practitioner bounded context — the platform-scoped professional identity
layer that sits above all tenant contexts. This blueprint answers three questions
that block all downstream implementation:

1. What is `PractitionerProfile` and where does it live?
2. What is the `StudioCollaboration` state machine?
3. Which events cross context boundaries, and in which direction?

---

## Ubiquitous Language

| Term | Definition |
|---|---|
| **Practitioner** | Any person who offers a skilled practice to others (yoga teacher, tattoo artist, personal trainer, therapist, etc.). Platform-scoped identity. |
| **PractitionerProfile** | The portable professional identity aggregate. No TenantId. Owned by the platform actor. |
| **PractitionerDiscipline** | Value object describing what the practitioner practises (e.g. Hatha Yoga, Tattoo Art, Pilates). Multi-discipline supported. |
| **Намір (Intention)** | The first public act. Completing a PractitionerProfile with at least one discipline and an availability window makes the practitioner discoverable. |
| **Studio** | A tenant-scoped venue that provides physical space, scheduling infrastructure, and community. |
| **StudioCollaboration** | The tenant-scoped linking aggregate between a Practitioner and a Studio. Governs the collaboration lifecycle. |
| **InstructorAssignment** | _Deprecated (DEC-031, 2026-06-16)._ Retired as an aggregate in favour of `StudioInstructor` roster + `ScheduleSlot.InstructorId`, with collaboration-gated "scheduling rights" handled as authorization. See `practitioner-client-relationship-blueprint.md` §3/§13.6. Originally: a tenant-scoped operational link activating when StudioCollaboration is Active. |
| **TrustLedger** | Append-only platform-scoped ledger of trust acts for a practitioner. Balance is derived, never stored. |
| **TrustLedgerEntry** | An immutable record of a single trust act: type, delta, timestamp, correlation ID, participant actor IDs. |
| **Щабель (Milestone)** | A portable, actor-owned trust waypoint issued when a Довіра threshold is crossed. |
| **PublicPage** | The practitioner's publicly accessible booking and profile page. Discoverable once Намір is declared. |
| **PlatformActorId** | The platform-level identity key — a UUID not scoped to any tenant. |

---

## 1. Bounded Context: Practitioner

### Scope

The Practitioner context owns:
- `PractitionerProfile` aggregate (platform-scoped)
- `TrustLedger` aggregate (platform-scoped, per practitioner)
- `TrustLedgerEntry` entity (append-only, within TrustLedger)
- `Щабель` (milestone) issuance
- `PublicPage` read model projection
- `PractitionerDiscipline` value object

The Practitioner context does **not** own:
- `StudioCollaboration` — owned by the Studio tenant context
- `InstructorAssignment` — owned by the Scheduling tenant context
- `Booking`, `Session`, `Attendance` — tenant-scoped contexts
- `Gamification` points or badges — tenant-scoped

### Persistence boundary

`PractitionerProfile` and `TrustLedger` live in a dedicated `PlatformDbContext`
with no `TenantId` column. All other module contexts use `TenantDbContext`.
These two contexts must never be joined at the database level.

```
PlatformDbContext          TenantDbContext (per-schema or shared + TenantId)
─────────────────          ──────────────────────────────────────────────────
PractitionerProfiles       StudioCollaborations  (TenantId + PlatformActorId)
TrustLedgerEntries         InstructorAssignments (TenantId + PlatformActorId)
TrustMilestones            Bookings, Sessions, Attendance, ...
```

Cross-context reads use:
- `PlatformActorId` as the join key (never exposed as FK in TenantDbContext)
- Projection queries (read models) — never ORM navigation across contexts

---

## 2. Aggregate: PractitionerProfile

### Identity and ownership

```csharp
// IPlatformOwned — no TenantId, enforced by PlatformScopeInvariantTests
public sealed class PractitionerProfile : IPlatformOwned
{
    public PlatformActorId ActorId { get; }
    public PractitionerName Name { get; private set; }
    public IReadOnlyList<PractitionerDiscipline> Disciplines { get; }
    public ProfileStatus Status { get; private set; }
    public bool NamirDeclared { get; private set; }
    // ...
}
```

### Invariants

- `ActorId` is set at creation and immutable.
- `TenantId` must never appear on this aggregate.
- Profile transitions are triggered by explicit commands, never by setters.
- `NamirDeclared` becomes `true` when the profile meets the minimum completeness
  criteria: name, at least one discipline, at least one availability window or
  published public page.

### State machine

```mermaid
stateDiagram-v2
    [*] --> Draft : CreateProfile

    Draft --> Active : DeclareNamir\n(name + discipline + availability)
    Draft --> Deleted : DeleteProfile

    Active --> Suspended : SuspendProfile\n(platform admin, policy violation)
    Active --> Deleted : DeleteProfile\n(GDPR erasure request)

    Suspended --> Active : ReinstateProfile
    Suspended --> Deleted : DeleteProfile

    Deleted --> [*]

    note right of Active
        Discoverable in public search.
        TrustLedger accumulates acts.
        StudioCollaboration invitations accepted.
    end note

    note right of Draft
        Exists in system.
        Not discoverable.
        No trust acts recorded.
    end note
```

### Domain events

| Event | Trigger | Consumers |
|---|---|---|
| `PractitionerProfileCreated` | `CreateProfile` command | Platform analytics |
| `NamirDeclared` | Profile reaches minimum completeness | PublicPage projection, TrustLedger (initial delta) |
| `PractitionerProfileSuspended` | retired (#12185): operator hiding is the `SubjectHiding` layer | — |
| `PractitionerProfileDeleted` | GDPR erasure | TrustLedger (anonymise), PublicPage (remove), StudioCollaboration (end) |
| `DisciplineAdded` | `AddDiscipline` command | PublicPage projection |
| `AvailabilityWindowSet` | `SetAvailability` command | PublicPage projection |

---

## 3. Aggregate: TrustLedger

### Identity and ownership

```csharp
public sealed class TrustLedger : IPlatformOwned
{
    public PlatformActorId ActorId { get; }
    private readonly List<TrustLedgerEntry> _entries = [];

    // Balance is always derived — never stored as a field.
    public decimal Balance => _entries.Sum(e => e.Delta);

    public void RecordAct(TrustActType actType, decimal delta,
                          IReadOnlyList<PlatformActorId> participants,
                          Guid correlationId) { ... }
}
```

### Constitutional invariants (enforced in code)

- `Balance` is a computed property. No persisted balance column exists.
- `RecordAct` validates that the calling actor is in `participants` (shared-act invariant).
- `TrustLedgerEntry` is an immutable record — no update or delete methods exist.
- `delta` may be negative but `Balance` floor is 0: `Math.Max(0, _entries.Sum(...))`.

### TrustLedgerEntry

```csharp
public sealed record TrustLedgerEntry(
    Guid EntryId,
    TrustActType ActType,
    decimal BaseDelta,
    decimal Multiplier,        // 1.0 for commercial; >1.0 for altruistic; <0 for deception
    decimal EffectiveDelta,    // BaseDelta * Multiplier
    IReadOnlyList<PlatformActorId> Participants,
    DateTimeOffset OccurredAt,
    Guid CorrelationId
);
```

---

## 4. Aggregate: StudioCollaboration

StudioCollaboration is **tenant-scoped** — it lives in the Studio/Scheduling
tenant context, not in the Practitioner platform context.

It is the bridge between a platform-level practitioner and a tenant-level studio.

```csharp
public sealed class StudioCollaboration : ITenantOwned
{
    public TenantId TenantId { get; }               // the studio's tenant
    public PlatformActorId PractitionerId { get; }  // platform-level reference
    public CollaborationStatus Status { get; private set; }
    public CollaborationPartyRole InitiatedBy { get; private set; }  // which side asked (DEC-129)
    public CollaborationPartyRole PausedBy { get; private set; }     // whose pause it is, while paused
    // ...
}
```

### State machine

```mermaid
stateDiagram-v2
    [*] --> Invited : InvitePractitioner\n(either side asks)

    Invited --> Active : AcceptInvitation\n(the addressee)
    Invited --> Declined : DeclineInvitation\n(the addressee)
    Invited --> Withdrawn : WithdrawInvitation\n(the initiator)

    Active --> Paused : PauseCollaboration\n(either party)
    Active --> Ended : EndCollaboration\n(either party)

    Paused --> Active : ResumeCollaboration\n(whoever paused)
    Paused --> Ended : EndCollaboration

    Declined --> [*]
    Withdrawn --> [*]
    Ended --> [*]

    note right of Active
        InstructorAssignment is gated here.
        Practitioner can publish sessions in this studio.
        Порука endorsement eligible.
    end note

    note right of Paused
        No new sessions. Existing bookings honoured.
        InstructorAssignment suspended.
    end note
```

### Who may take each transition (DEC-129, #5544)

**The invitation travels in both directions, and that is what decides the first three.** This state
machine annotated `Accept`/`Decline` «(practitioner)» and `Withdraw` «(studio)» from the day it was
written, because a studio was then the only side that could invite. Since #4785 a practitioner can ask
a studio for space through the same `InviteCollaborationHandler`, and the row it produces is identical
— so those annotations were true of a *direction*, and were being read as true of a *transition*.

`Invite` therefore records **`InitiatedBy`**, resolved from the inviter's own identities the same way
`End` resolves its ender. From it everything else follows: an invitation is **answered by its
addressee** (`Accept`/`Decline` — `studio_collaboration.not_the_addressee`) and **withdrawn by its
initiator** (`studio_collaboration.not_the_initiator`). Declining and withdrawing are not one act under
two names: one refuses an offer, the other takes it back.

**`Pause` is either party's**, having proved they are a party — a pause that needs the other side's
agreement leaves a party captive, which is the reasoning DEC-128 applied to ending. **`Resume` belongs
to the side that paused** (`PausedBy`, `studio_collaboration.not_the_pausing_party`), because the
opposite case is the mirror failure: a pause the other side can lift the moment it lands is not a
pause. The other side is not trapped by that — `End` remains unilateral for either party, from
`Paused` as much as from `Active` — so what the rule removes is the power to overrule someone else's
break, not the freedom to leave. `PausedBy` is cleared when the collaboration leaves `Paused`.

**`GrantPoruka` is the studio's alone** (`studio_collaboration.not_the_studio`), and its guard is not
interchangeable with the others': it appends to an **append-only** `TrustLedger` (DEC-020), so an entry
written by the wrong hand cannot be deleted, only compensated. Порука is an endorsement the studio
stakes its own Довіра on — one that anyone could write on the studio's behalf would endorse nothing.
Its affordance lives on the studio's own instructor roster, never on the practitioner's page.

A row invited before `InitiatedBy` existed — or paused before `PausedBy` did — carries `Unknown` and
keeps the pre-#5544 rule for that transition — either party, having first proved it is a party. Nothing can reconstruct the direction after
the fact, and a backfilled guess would re-open the very hole this closed.

### Ending — who may, and what it does not touch (DEC-128, #5505)

**Either party, independently.** The state machine above has said `EndCollaboration (either party)`
since it was written, but until #5505 only the practitioner had a caller: a studio could invite
someone and had no way out of the collaboration it started. The studio's affordance now lives on its
own instructor roster (`docs/ui/pages/practitioner/instructors/spec.md`), on a linked row.

**The aggregate decides who is a party.** `End(reasonCode, CollaborationParty endedBy)` takes the
caller's own identities — their platform actor id, and the tenant they hold the `Host` role for — and
compares them against its own `TenantId`/`PractitionerActorId`. Neither ⇒
`studio_collaboration.not_a_party` (403). A caller cannot assert which party they are; before this,
the collaboration id was the whole credential. `CollaborationEnded` carries `EndedBy`, so a teacher
leaving and a studio letting one go are distinguishable — they are different events with the same name.

**Ending does not reach into the schedule.** `CollaborationEnded` unlinks the studio's
`StudioInstructor` row (#4390) and stops there: the row survives, every `ScheduleSlot` naming it keeps
naming it, and no booking is cancelled or moved. Those classes keep running under the studio's own
roster entry. What ends is the *person's* connection to them — they leave that person's
`/practitioner/schedule`, calendar sync and booking notifications, and the studio's public page stops
linking to their profile. The unlink is asynchronous (outbox), so the roster row reads as linked for a
moment after the act.

### Guards

- **Every transition takes the CALLER'S OWN identities and the aggregate decides which party they are**
  (`CollaborationParty` / `CollaborationPartyResolver`, DEC-128/DEC-129). A caller who is neither the
  practitioner nor the studio is refused with `studio_collaboration.not_a_party` — including on
  `Invite`. The collaboration id is not a credential.
- `InstructorAssignment` can only be created when `StudioCollaboration.Status == Active`.
- If `PractitionerProfile` is `Suspended` or `Deleted`, all `Active` collaborations
  transition to `Paused` or `Ended` respectively via domain event reaction.

### Domain events

| Event | Trigger | Consumers |
|---|---|---|
| `CollaborationInvited` | `InvitePractitioner` | Notifications → Practitioner |
| `CollaborationActivated` | `AcceptInvitation` | Scheduling (create InstructorAssignment), TrustLedger (mutual delta) |
| `CollaborationPaused` | `PauseCollaboration` | Scheduling (suspend InstructorAssignment), Notifications |
| `CollaborationEnded` | `EndCollaboration` | Scheduling (remove InstructorAssignment), Notifications, TrustLedger (final delta) |
| `PorukaGranted` | Studio grants endorsement (DEC-129 — the studio, enforced in the aggregate) | TrustLedger (studio, neutral +1, appended directly in `GrantPorukaHandler` — same module, not an outbox consumer; invariant 3 forbids a background caller. The altruism-multiplier framing this row previously used is stale: multipliers are forced neutral pre-community per DEC-027. Wired #4370) |

---

## 5. Scenario: Practitioner Onboards to a Studio

```mermaid
sequenceDiagram
    actor Practitioner
    actor StudioAdmin
    participant PractitionerContext as Practitioner Context
    participant StudioContext as Studio/Scheduling Context
    participant TrustLedger as Trust Ledger
    participant Notifications

    StudioAdmin->>StudioContext: InvitePractitioner(practitionerId, studioId)
    StudioContext->>StudioContext: Create StudioCollaboration [Invited]
    StudioContext-->>Notifications: CollaborationInvited
    Notifications-->>Practitioner: "Studio X invited you to collaborate"

    Practitioner->>PractitionerContext: ViewInvitation(collaborationId)
    PractitionerContext-->>Practitioner: invitation details

    Practitioner->>StudioContext: AcceptInvitation(collaborationId)
    StudioContext->>StudioContext: StudioCollaboration → Active
    StudioContext-->>StudioContext: Create InstructorAssignment
    StudioContext-->>TrustLedger: CollaborationActivated\n(mutual +Довіра delta)
    TrustLedger->>TrustLedger: RecordAct for Practitioner
    TrustLedger->>TrustLedger: RecordAct for Studio
    StudioContext-->>Notifications: CollaborationActivated
    Notifications-->>Practitioner: "Collaboration with Studio X is now active"
    Notifications-->>StudioAdmin: "Practitioner accepted"
```

---

## 6. Scenario: Student Books via PractitionerPublicPage

```mermaid
sequenceDiagram
    actor Student
    participant PublicPage as PublicPage (Read Model)
    participant BookingContext as Booking Context
    participant PractitionerContext as Practitioner Context
    participant TrustLedger as Trust Ledger
    participant Notifications

    Student->>PublicPage: Browse sessions for Practitioner X
    PublicPage-->>Student: available sessions (from Scheduling read model)

    Student->>BookingContext: CreateBooking(sessionId, studentId)
    BookingContext->>BookingContext: validate capacity + student Довіра threshold
    BookingContext->>BookingContext: Booking [Confirmed]
    BookingContext-->>Notifications: BookingConfirmed
    Notifications-->>Student: booking confirmation

    Note over BookingContext,TrustLedger: After session completes

    BookingContext-->>TrustLedger: SessionCompleted\n(practitioner +Довіра from students)
    BookingContext-->>TrustLedger: BookingHonoured\n(student +Довіра from practitioner)
    TrustLedger->>TrustLedger: RecordAct — check shared-act invariant
    TrustLedger->>TrustLedger: Apply multiplier (altruistic if free session)
    TrustLedger->>TrustLedger: Evaluate milestone threshold → issue Щабель if crossed
```

---

## 7. Cross-Context Event Flow

```mermaid
sequenceDiagram
    participant PC as Practitioner Context\n(platform-scoped)
    participant SC as Studio/Scheduling Context\n(tenant-scoped)
    participant BC as Booking Context\n(tenant-scoped)
    participant TL as Trust Ledger\n(platform-scoped)
    participant NC as Notifications Context\n(tenant-scoped)
    participant GC as Gamification Context\n(tenant-scoped)

    Note over PC,GC: PlatformActorId is the cross-context key

    PC-->>SC: NamirDeclared → practitioner becomes invitable
    SC-->>TL: CollaborationActivated → mutual trust delta
    SC-->>NC: CollaborationInvited / Activated / Ended → notifications
    BC-->>TL: SessionCompleted → practitioner trust delta
    BC-->>TL: BookingHonoured → student trust delta
    BC-->>GC: SessionCompleted → tenant gamification points
    TL-->>PC: MilestoneThresholdCrossed → issue Щабель
    PC-->>NC: ProfileSuspended → notify active collaborations
```

### Direction rules

| From | To | Mechanism |
|---|---|---|
| Practitioner Context | Studio Context | Domain event (`NamirDeclared`) |
| Studio Context | Trust Ledger | Domain event (`CollaborationActivated`) |
| Booking Context | Trust Ledger | Domain event (`SessionCompleted`, `BookingHonoured`) |
| Booking Context | Gamification | Domain event (`SessionCompleted`) — tenant-scoped only |
| Trust Ledger | Practitioner Context | Domain event (`MilestoneThresholdCrossed`) |
| Any context | Notifications | Domain events consumed by Notifications context |

**No context may read another context's internal aggregates directly.**
All cross-context reads go through published read models or query contracts.

---

## 8. Commands and Queries

### Practitioner Context

| Command | Actor | Description |
|---|---|---|
| `CreatePractitionerProfile` | Platform user (registration) | Creates profile in Draft state |
| `DeclareNamir` | Practitioner | Activates profile for discovery |
| `AddDiscipline` | Practitioner | Adds a PractitionerDiscipline |
| `SetAvailabilityWindow` | Practitioner | Sets availability for discovery and booking |
| `RequestErasure` | Practitioner | GDPR Art.17 — anonymise ledger, delete profile |

| Query | Consumer | Description |
|---|---|---|
| `GetPractitionerPublicProfile` | Public / Student | Returns discoverable profile data |
| `GetPractitionerTrustSummary` | Practitioner (self only) | Full ledger summary, balance, milestones |
| `SearchPractitioners` | Public / Student | Discovery query ranked by **relevance** (discipline / place / time / relationship), **not** by Довіра — trust is not a ranking signal (DEC-035; trust-mechanism-spec telos). |

### Studio Context (StudioCollaboration)

| Command | Actor | Description |
|---|---|---|
| `InvitePractitioner` | StudioAdmin | Creates collaboration in Invited state |
| `AcceptInvitation` | Practitioner | Transitions to Active |
| `DeclineInvitation` | Practitioner | Terminates |
| `PauseCollaboration` | Either | Suspends operational link |
| `ResumeCollaboration` | Either | Restores operational link |
| `EndCollaboration` | Either | Permanently ends |
| `GrantPoruka` | StudioAdmin | Tenant-level endorsement |

---

## 9. Value Objects

| Value Object | Owner | Description |
|---|---|---|
| `PlatformActorId` | BuildingBlocks | Portable platform-level identity UUID |
| `PractitionerName` | Practitioner | Validated display name |
| `PractitionerDiscipline` | Practitioner | Discipline type + optional specialisation |
| `TrustDelta` | TrustLedger | Signed decimal with multiplier breakdown |
| `TrustTierLabel` | TrustLedger | Enum: Намір / Учень / Практик / Майстер / Наставник |
| `AvailabilityWindow` | Practitioner | Day-of-week + time range |

---

## 10. Error Codes

| Code | Context | Meaning |
|---|---|---|
| `practitioner.profile_not_found` | Practitioner | Profile does not exist |
| `practitioner.namir_already_declared` | Practitioner | Idempotent — Намір already active |
| `practitioner.discipline_required` | Practitioner | Cannot declare Намір without at least one discipline |
| `practitioner.profile_suspended` | Practitioner | Operation not allowed while suspended |
| `collaboration.invitation_not_found` | Studio | Collaboration invitation does not exist |
| `collaboration.not_active` | Studio | Operation requires Active collaboration |
| `collaboration.already_exists` | Studio | Active or Invited collaboration with this practitioner exists |
| `trust.shared_act_violation` | TrustLedger | Calling actor is not a participant in the act |
| `trust.system_actor_prohibited` | TrustLedger | System context cannot emit trust delta |

---

## 11. Tenant Rules

| Rule | Applies to |
|---|---|
| `PractitionerProfile` has no `TenantId` — enforced by `PlatformScopeInvariantTests` | Practitioner Context |
| `StudioCollaboration` always carries `TenantId` | Studio Context |
| `InstructorAssignment` always carries `TenantId` | Scheduling Context |
| Cross-context queries use `PlatformActorId` as join key — never FK navigation | All contexts |
| Practitioner data in `PlatformDbContext` is never filtered by `TenantId` | Persistence |
| Tenant admins cannot read a practitioner's `TrustLedger` | Privacy |

---

## 12. Persistence Impact

| Aggregate / Read Model | DbContext | Key columns |
|---|---|---|
| `PractitionerProfile` | `PlatformDbContext` | `ActorId` (UUID) |
| `TrustLedgerEntry` | `PlatformDbContext` | `EntryId`, `ActorId`, `OccurredAt` |
| `TrustMilestone` | `PlatformDbContext` | `ActorId`, `MilestoneLevel`, `IssuedAt` |
| `StudioCollaboration` | `TenantDbContext` | `CollaborationId`, `TenantId`, `PlatformActorId` |
| `InstructorAssignment` | `TenantDbContext` | `AssignmentId`, `TenantId`, `PlatformActorId` |
| `PractitionerPublicPage` (read model) | `PlatformDbContext` read replica | `ActorId` |

Migration note: `TrustLedgerEntry` must have no `UPDATE` or `DELETE` migrations
ever generated. Append-only enforced at application layer + DB constraint (no PK
update trigger). Anonymisation on erasure uses an `UPDATE` to the `ActorId` column
only — replacing UUID with a sentinel value.

---

## 13. Open Questions

| Question | When to resolve |
|---|---|
| DEC-024: Altruism multiplier M values | Before TrustLedger implementation |
| DEC-025: Deception signal threshold ("consistent pattern" definition) | Before TrustLedger implementation |
| DEC-026: Milestone threshold values per Щабель stage | Before milestone issuance implementation |
| DEC-026: Milestone credential format (JSON export vs W3C VC) | Post-MVP ADR |
| Nastavnik stage verification — "investment in others' growth" measurable definition | Before milestone implementation |
| `PractitionerPublicPage` — which fields are visible before Намір? | Before public discovery implementation |
| Multi-discipline practitioner — separate TrustLedger per discipline or unified? | Before Practitioner context blueprint final review |
| Student trust threshold — who sets it, per studio or platform-wide? | Before Student context design |

---

## Trace IDs

- `TRC-PRACTITIONER-FIRST-001` — this document
- `TRC-TRUST-ECONOMY-001` — Довіра mechanics
- `TRC-MISSION-001` — philosophical foundation
- `TRC-CONSTITUTION-001` — product commitments
