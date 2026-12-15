# Domain Scenarios Blueprint — Practitioner-First

Trace ID: TRC-SCENARIOS-001
Parent epic: #450
Related: TRC-PRACTITIONER-FIRST-001, TRC-TRUST-ECONOMY-001, TRC-INTEGRATIONS-OWNERSHIP-001

---

## Purpose

Document the primary domain scenarios that flow from the practitioner-first model.
Each scenario defines the full actor interaction, domain event chain, trust
implications, and notification triggers. These scenarios are the source of truth
for Feature issue scoping under Epics #450–#453.

---

## Scenario index

| # | Scenario | Primary actors | Trust impact |
|---|---|---|---|
| S-01 | Student discovers and books via PractitionerPublicPage | Student, Practitioner | Student +Довіра (booking act); Practitioner +Довіра (session completion) |
| S-02 | Practitioner publishes a session in a studio | Practitioner, Studio | None at publish; mutual +Довіра on completion |
| S-03 | Practitioner selects and joins a studio | Practitioner, StudioAdmin | Mutual +Довіра on CollaborationActivated |
| S-04 | Session cancellation with sufficient notice | Practitioner or Studio | Neutral / small positive |
| S-05 | Late cancellation or no-show | Practitioner, Student, or Studio | Negative delta, possible deception multiplier |
| S-06 | Substitution — practitioner replaced with notice | Studio, Substitute Practitioner, Students | Studio +Довіра for handling with care; substitute +Довіра for stepping in |

---

## S-01 — Student discovers and books via PractitionerPublicPage

### Context

A student has no prior relationship with the practitioner. They find the
practitioner through platform discovery (search, referral, or direct link)
and book a session through the practitioner's public page.

This is the zero-to-one moment for the student–practitioner relationship.
Student Довіра threshold is checked: a student at Намір level can book;
high-trust practitioners may set a higher threshold for new students.

### Happy path

```mermaid
sequenceDiagram
    actor Student
    participant Discovery as Platform Discovery
    participant PublicPage as PractitionerPublicPage
    participant BookingCtx as Booking Context
    participant TrustLedger as Trust Ledger
    participant Notifications

    Student->>Discovery: search(discipline, location, availability)
    Discovery-->>Student: ranked practitioner list\n(Довіра-based ranking)

    Student->>PublicPage: view(practitionerId)
    PublicPage-->>Student: profile, disciplines, schedule, tier label

    Student->>BookingCtx: CreateBooking(sessionId, studentId)
    BookingCtx->>BookingCtx: check student Довіра ≥ practitioner threshold
    BookingCtx->>BookingCtx: check capacity
    BookingCtx->>BookingCtx: Booking [Confirmed]
    BookingCtx-->>Notifications: BookingConfirmed
    Notifications-->>Student: confirmation + session details
    Notifications-->>Practitioner: new booking notification

    Note over BookingCtx,TrustLedger: After session completes

    BookingCtx-->>TrustLedger: BookingHonoured (student attended)
    BookingCtx-->>TrustLedger: SessionCompleted (practitioner delivered)
    TrustLedger->>TrustLedger: RecordAct — validate shared-act invariant\napply multiplier (free session → ×M>1.0)
    TrustLedger->>TrustLedger: check milestone threshold → issue Щабель if crossed
```

### Trust events

| Act | Actor | Delta direction |
|---|---|---|
| `BookingMadeOnTime` | Student | +Довіра (student) from practitioner |
| `SessionCompleted` | Practitioner | +Довіра (practitioner) from student |
| `AttendanceConfirmed` | Student | +Довіра (student) |
| `ReviewLeftForSession` | Student | +Довіра (student: act of giving feedback); +Довіра (practitioner) |

### Edge cases

| Case | Behaviour |
|---|---|
| Student Довіра below practitioner threshold | Booking shown as available; practitioner may accept or decline manually |
| Session is free (community) | Altruism multiplier applied to practitioner delta |
| Student cancels with sufficient notice | Neutral delta; cancellation window defined by studio/practitioner policy |
| Practitioner cancels after student books | Negative delta for practitioner; student notified, booking refunded |

---

## S-02 — Practitioner publishes a session in a studio

### Context

A practitioner with an Active `StudioCollaboration` publishes a session
in that studio's schedule. The session appears on both the studio's
schedule and the practitioner's PublicPage.

```mermaid
sequenceDiagram
    actor Practitioner
    participant PractitionerCtx as Practitioner Context
    participant SchedulingCtx as Scheduling Context\n(tenant-scoped)
    participant PublicPage as PublicPage (read model)
    participant Notifications

    Practitioner->>SchedulingCtx: PublishSession(studioId, discipline,\ndate, time, capacity, fee)
    SchedulingCtx->>SchedulingCtx: validate InstructorAssignment is Active
    SchedulingCtx->>SchedulingCtx: ScheduleSlot [Published]
    SchedulingCtx-->>PublicPage: SessionPublished event\n→ update practitioner page
    SchedulingCtx-->>PublicPage: SessionPublished event\n→ update studio schedule
    SchedulingCtx-->>Notifications: SessionPublished
    Notifications-->>Practitioner: "Your session is live"

    Note over SchedulingCtx: Students can now discover and book
```

### Business rules

- Session cannot be published if `StudioCollaboration.Status ≠ Active`.
- Session must have at least one discipline matching a practitioner discipline.
- `fee = 0` is valid — marks session as community (altruism multiplier eligible).
- Studio admin can co-publish on behalf of practitioner if collaboration terms allow.

---

## S-03 — Practitioner selects and joins a studio

### Context

A practitioner with sufficient Довіра (Учень or above) decides to collaborate
with a studio. The studio initiates the formal invitation; the practitioner accepts.
This is covered in detail in the Practitioner-First Blueprint (TRC-PRACTITIONER-FIRST-001)
S-03 and S-05 diagrams. Here we document the trust implications and edge cases
not covered in the blueprint.

### Trust implications of Порука

If the studio grants Порука (endorsement) to an emerging practitioner:

```mermaid
sequenceDiagram
    actor StudioAdmin
    participant StudioCtx as Studio Context
    participant TrustLedger as Trust Ledger (Platform)

    StudioAdmin->>StudioCtx: GrantPoruka(collaborationId)
    Note over StudioCtx: Practitioner has low Довіра\n(emerging talent, high risk for studio)

    StudioCtx->>TrustLedger: PorukaGranted\n(practitionerId, studioId, isEmergingTalent=true)
    TrustLedger->>TrustLedger: RecordAct for Studio\nact=AltruisticEndorsement\nmultiplier=×M>1.0 (emerging talent)
    TrustLedger->>TrustLedger: RecordAct for Practitioner\n(endorsement shown within studio context, not a ranking input)

    Note over TrustLedger: Studio's Довіра grows faster\nfor endorsing talent over\nendorsing the already-successful
```

### Порука accountability

If the endorsed practitioner later behaves badly (late cancellations, deception signals):

- The studio's `PorukaGranted` act becomes attributable to the outcome.
- Studio receives a negative delta proportional to the severity of the practitioner's conduct.
- This is not punishment — it is the natural consequence of the shared act.
  The studio co-authored the practitioner's presence in that context.

---

## S-04 — Cancellation with sufficient notice

### Context

A practitioner or studio cancels a session with notice that falls within the
platform-defined (or tenant-configured) cancellation window.

```mermaid
sequenceDiagram
    actor Practitioner
    participant SchedulingCtx as Scheduling Context
    participant BookingCtx as Booking Context
    participant TrustLedger as Trust Ledger
    participant Notifications

    Practitioner->>SchedulingCtx: CancelSession(sessionId, reason)
    SchedulingCtx->>SchedulingCtx: validate notice window ≥ policy minimum
    SchedulingCtx->>SchedulingCtx: ScheduleSlot [Cancelled]
    SchedulingCtx-->>BookingCtx: SessionCancelled
    BookingCtx->>BookingCtx: cancel all Bookings → [Cancelled]
    BookingCtx-->>Notifications: SessionCancelledWithNotice
    Notifications-->>Students: cancellation notice + refund info
    BookingCtx-->>TrustLedger: CancellationWithSufficientNotice
    TrustLedger->>TrustLedger: RecordAct — neutral or small positive\n(responsible behaviour acknowledged)
```

### Business rules

- Notice window is configurable per tenant (default: platform minimum).
- Refund eligibility follows the studio's payment policy.
- Positive delta is small — responsible cancellation is expected, not heroic.
- Platform minimum notice window is a constitutional floor: tenants may increase it,
  never reduce it below the platform minimum.

---

## S-05 — Late cancellation or no-show

### Context

A practitioner cancels after the notice window expires, or a student does not
attend without cancelling. Both are recorded as negative acts.

```mermaid
sequenceDiagram
    participant SchedulingCtx as Scheduling Context
    participant BookingCtx as Booking Context
    participant TrustLedger as Trust Ledger
    participant Notifications

    Note over SchedulingCtx: Session start time passed.\nAttendance window open.

    SchedulingCtx->>BookingCtx: AttendanceWindowOpened(sessionId)
    BookingCtx->>BookingCtx: mark unattended Bookings as [NoShow]

    BookingCtx-->>TrustLedger: NoShowRecorded(studentId)
    TrustLedger->>TrustLedger: RecordAct — negative delta (student)
    TrustLedger->>TrustLedger: check pattern: repeated no-shows\n→ elevated negative multiplier

    Note over TrustLedger: Practitioner late cancellation path

    BookingCtx-->>TrustLedger: LateCancellation(practitionerId)
    TrustLedger->>TrustLedger: RecordAct — negative delta (practitioner)
    BookingCtx-->>Notifications: LateCancellationNotice → Students
```

### Deception multiplier trigger

If a practitioner repeatedly cancels late while simultaneously receiving positive
Порука signals from a studio — participants may signal a mismatch between declared
commitment and actual behaviour. This activates the deception evaluation path
(DEC-025, superseded by DEC-027): if signals converge on a pattern of intentional
misrepresentation, the negative multiplier *would* apply. It does not apply today —
DEC-027 forces every multiplier neutral (`M = 1.0`, `INV-TRUST-008` /
`trust.multiplier_not_neutral`) until a community exists to govern the weights
(Article III-B). The participant-evaluation model above is unchanged and intended;
it is inert only because the multiplier it modifies is inert.

---

## S-06 — Substitution handled with notice

### Context

A practitioner cannot deliver a session. The studio arranges a substitute
with notice to students. Handled well, this is a trust-building act for
the studio and for the substitute practitioner.

```mermaid
sequenceDiagram
    actor StudioAdmin
    actor SubstitutePractitioner
    participant SchedulingCtx as Scheduling Context
    participant BookingCtx as Booking Context
    participant TrustLedger as Trust Ledger
    participant Notifications

    StudioAdmin->>SchedulingCtx: RecordSubstitution(sessionId,\nsubstituteId, reason, noticeGiven=true)
    SchedulingCtx->>SchedulingCtx: update InstructorAssignment → Substitute
    SchedulingCtx-->>Notifications: SubstitutionNotice → all booked Students
    Notifications-->>Students: "Session proceeding with [Substitute]. You may cancel."

    Note over SchedulingCtx: Session proceeds with substitute

    BookingCtx-->>TrustLedger: SubstitutionHandledWithNotice(studioId)
    TrustLedger->>TrustLedger: RecordAct — Studio +Довіра\nmultiplier applied (at-cost behaviour)

    BookingCtx-->>TrustLedger: SessionCompleted(substituteId)
    TrustLedger->>TrustLedger: RecordAct — Substitute +Довіра\nmultiplier = personal cost (stepped in at short notice)
```

### Trust weight rationale

The substitute practitioner stepped in at short notice, likely at personal cost
(rescheduling their own time, no advance preparation). This is precisely the
class of act the altruism multiplier is designed for: costly altruism, highest
multiplier tier.

The studio handled the situation responsibly — students were notified, the session
continued. This is a `SubstitutionHandledWithNotice` act with a positive multiplier.

If the studio had NOT notified students (last-minute surprise) — the same act
carries a negative delta for the studio.

---

## Notification trigger map

| Domain event | Recipients | Channel | Urgency |
|---|---|---|---|
| `BookingConfirmed` | Student | Email + in-app | Normal |
| `SessionPublished` | Subscribed students | In-app | Normal |
| `CollaborationInvited` | Practitioner | Email + in-app | Normal |
| `CollaborationActivated` | Both parties | In-app | Normal |
| `SessionCancelledWithNotice` | Booked students | Email + in-app | High |
| `LateCancellationNotice` | Booked students | Email + in-app + push | Urgent |
| `SubstitutionNotice` | Booked students | Email + in-app + push | High |
| `NoShowRecorded` | Practitioner (about student) | In-app | Low |
| `MilestoneReached` | Actor (self) | In-app | Normal |
| `PractitionerIntegrationSyncFailed` | Practitioner | In-app | Normal |

---

## Cross-scenario trust invariant validation

Every scenario above must be validated against the constitutional invariants:

| Invariant | Validation |
|---|---|
| Acts only (§1) | Every trust delta in scenarios above is triggered by a domain event from a real act. No background jobs. |
| Shared act required (§2) | Every `RecordAct` call includes `participants` — validated that the calling actor is listed. |
| System has no subjectivity (§3) | System records the act; trust delta flows from participant events, not from system evaluation. |
| Non-convertibility (§4) | No scenario allows Довіра to be exchanged for money or services. |
| Non-negative (§5) | No scenario produces a negative **balance** — `Balance` is floored at 0 on the aggregate. Below the floor the sum is **carried, not absorbed** (DEC-079): later positive acts repay it before the balance moves, and only the actor themselves can see that they are there. |
| Immutable ledger (§6) | All `RecordAct` calls are append-only. No update or delete path in any scenario. |
| Privacy by default (§7) | No scenario exposes one actor's act history to another. Aggregated signals only are public. |

---

## Open questions for Feature-level design

| Question | Blocks | Status |
|---|---|---|
| Attendance window duration — how long after session start before no-show is recorded? | S-05 | Open |
| Student cancellation policy — who configures the window (platform, studio, practitioner)? | S-01, S-04 | **DEC-060** — two-tier base (platform floor + studio), three-tier Pro (+ practitioner override ≥ studio) |
| Substitute practitioner — must they have an Active collaboration with the studio? | S-06 | **DEC-061** — yes, Active StudioCollaboration + scheduling grant required |
| Repeated no-show threshold — how many events before elevated multiplier triggers? | S-05 | Open |
| Practitioner-set student threshold — optional or mandatory feature? | S-01 | **DEC-060** — optional Pro-only feature |
| Do free-session altruism multipliers apply when the studio (not practitioner) set the fee=0? | S-01, S-02 | **DEC-062** — split-weight by PricingAuthority (Studio | Practitioner) |

---

## Trace IDs

- `TRC-SCENARIOS-001` — this document
- `TRC-PRACTITIONER-FIRST-001` — practitioner context blueprint
- `TRC-TRUST-ECONOMY-001` — Довіра mechanics
- `TRC-INTEGRATIONS-OWNERSHIP-001` — integration ownership model
