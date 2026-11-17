# Scheduling, Booking, Availability, Waitlist, and Event Calendar Backend Blueprint

Trace IDs: TRC-BOOKING-BACKEND-001, TRC-INDIVIDUAL-001
Parent epic: #370, feature #372

## Purpose

Define the backend architecture for scheduling, booking, availability management, waitlists, recurring events, attendance interactions, and calendar projections before any frontend or channel implementation starts.

All channels (Web, Telegram, Mobile, Public Booking) must use the same application-layer contracts.

---

## Ubiquitous Language

| Term | Definition |
|------|-----------|
| Class Type | A named studio activity (e.g. Yoga Flow, Pilates). Tenant-owned template. |
| Schedule | A planned sequence of class occurrences over a date range. |
| Schedule Slot | A single bookable class occurrence with start/end time and capacity. |
| Booking | A client's reservation for a schedule slot. |
| Waitlist Entry | A queued reservation request for a full slot. |
| Availability | The number of open spots on a schedule slot at a point in time. |
| Attendance Record | The outcome of a client's participation in a booked class. |
| Cancellation Window | The time before a class starts during which a booking can be cancelled without penalty. |
| Recurring Event | A class that repeats on a schedule (daily, weekly, custom). |
| Individual Session | A one-to-one `ScheduleSlot` (`ScheduleEventType.Individual`): capacity exactly 1, never part of a series (INV-SCH-006). Optionally by invitation (INV-SCH-007). |
| Calendar Projection | A read model aggregating slots and bookings for a date range view. |

---

## 1. Bounded Contexts

| Context | Ownership |
|---------|-----------|
| Scheduling | Class types, schedules, slot lifecycle, capacity rules. |
| Booking | Booking and waitlist lifecycle, booking policies. |
| Attendance | Attendance outcome per booked class. |
| Notifications | Reminder and confirmation triggers (consumer only). |
| Memberships | Visit entitlement validation (consumer only). |

Cross-context rule: Scheduling owns capacity numbers; Booking owns reservation state. Attendance does not modify Booking. All cross-context communication goes through domain events or explicit read contracts.

---

## 2. Business Workflows

### 2.1 Publish a Schedule Slot

Trigger: Studio admin creates or publishes a class occurrence.

Actors: StudioAdmin, Instructor.

Preconditions:
- Tenant is active.
- Class type exists.
- Instructor is available (optional at publish time).

Happy path:
1. Admin selects class type, date, time, instructor, and capacity.
2. Slot is created in Draft state.
3. Slot is published.
4. `ClassScheduled` event is raised.
5. Calendar projection is updated.

Alternative paths:
- Recurring slot: each occurrence is created as an individual slot linked to a recurrence group.
- Slot capacity is edited after publish: `SlotCapacityChanged` is raised and waitlist promotion is re-evaluated.

Failure cases:
- `scheduling.slot_time_conflict` — instructor double-booked.
- `scheduling.invalid_capacity` — capacity < 1.
- `scheduling.past_slot_publish_denied` — slot start time is in the past.

State changes:
- `ScheduleSlot: Draft -> Published`

Domain events produced:
- `ClassScheduled`
- `SlotCapacityChanged`
- `ScheduleSlotCancelled`

---

### 2.2 Book a Class

Trigger: Client or receptionist requests a booking for a published slot.

Actors: Client, Receptionist.

Preconditions:
- Tenant is active.
- Client exists in same tenant.
- Slot is published and in the future.
- Client has no existing confirmed booking for the same slot.

Happy path:
1. Slot availability is checked.
2. Booking is created in `Confirmed` state.
3. Slot available capacity is decremented.
4. `BookingCreated` event is raised.
5. Notification request is triggered.

Alternative paths:
- Slot is full → if policy allows waitlist, `WaitlistEntryCreated` is raised.
- Membership required → membership validation occurs before booking is confirmed.

Failure cases:
- `booking.class_is_full`
- `booking.duplicate_booking`
- `booking.slot_not_published`
- `membership.visits_exhausted`
- `membership.expired`
- `membership.frozen`
- `tenant.suspended`

State changes:
- `Booking: (none) -> Confirmed`
- `WaitlistEntry: (none) -> Queued`

Domain events produced:
- `BookingCreated`
- `WaitlistEntryCreated`

---

### 2.3 Cancel a Booking

Trigger: Client cancels a booking or admin cancels on client's behalf.

Preconditions:
- Booking is in `Confirmed` state.
- Cancellation is within the allowed window (policy-dependent).

Happy path:
1. Cancellation window is checked against policy.
2. Booking is cancelled.
3. Slot capacity is released.
4. `BookingCancelled` event is raised.
5. Waitlist is checked; first eligible entry is promoted if slot now available.
6. Notification is sent to promoted waitlist client.

Failure cases:
- `booking.cancellation_window_expired`
- `booking.already_cancelled`

State changes:
- `Booking: Confirmed -> Cancelled`
- `WaitlistEntry: Queued -> Promoted` (if applicable)

Domain events produced:
- `BookingCancelled`
- `WaitlistPromoted`

---

### 2.4 Mark Attendance

Trigger: Instructor or receptionist marks attendance after class starts.

Preconditions:
- Booking is in `Confirmed` state.
- Class start time has passed (or within grace window).

Happy path:
1. Attendance record is created with `Present` status.
2. `AttendanceMarked` event is raised.
3. Membership visit is consumed via event.

Alternative paths:
- Mark as `NoShow` → no membership visit consumed (policy-dependent).
- Mark as `Late` → attendance recorded; visit consumption per policy.

Failure cases:
- `attendance.already_marked`
- `attendance.booking_not_confirmed`

State changes:
- `AttendanceRecord: (none) -> Present / NoShow / Late`

Domain events produced:
- `AttendanceMarked`

Events consumed (by Memberships context):
- `AttendanceMarked` → triggers visit consumption.

---

### 2.5 Waitlist Promotion

Trigger: `BookingCancelled` or `SlotCapacityChanged` event.

Happy path:
1. Booking context receives cancellation or capacity-increase event.
2. Waitlist for the slot is ordered by queue position.
3. First eligible entry is promoted to `Confirmed`.
4. `WaitlistPromoted` event is raised.
5. Notification is triggered.

Failure cases:
- Client's membership is no longer valid at promotion time → entry is skipped; next entry is evaluated.

---

## 3. Aggregate Roots

### ScheduleSlot (Scheduling context)

Invariants:
- Capacity must be > 0.
- Slot cannot be published in the past.
- Slot cannot be cancelled if attendees have confirmed bookings (soft-cancel flow required).

Key behaviors:
- `Publish()`
- `UpdateCapacity(newCapacity)`
- `Cancel(reason)`

### Booking (Booking context)

Invariants:
- One confirmed booking per client per slot.
- Cancellation window enforced by policy.

Key behaviors:
- `Confirm()`
- `Cancel(cancelledBy, reason)`

### WaitlistEntry (Booking context)

Invariants:
- Ordered by creation time.
- One entry per client per slot.

Key behaviors:
- `Promote()`
- `Remove(reason)`

### AttendanceRecord (Attendance context)

Invariants:
- One record per booking.
- Idempotent: re-marking does not create duplicate records.

Key behaviors:
- `Mark(status, markedBy)`
- `Correct(newStatus, correctedBy, reason)`

---

## 4. Commands

| Command | Owning Context | Description |
|---------|---------------|-------------|
| `CreateScheduleSlotCommand` | Scheduling | Create a new slot (draft). |
| `PublishScheduleSlotCommand` | Scheduling | Publish a draft slot. |
| `UpdateSlotCapacityCommand` | Scheduling | Change capacity of published slot. |
| `CancelScheduleSlotCommand` | Scheduling | Cancel a slot and notify affected bookings. |
| `CreateBookingCommand` | Booking | Create a confirmed booking or waitlist entry. |
| `CancelBookingCommand` | Booking | Cancel a confirmed booking. |
| `SealActOccurrenceCommand` | Attendance | Seal a class occurrence and consume membership visits from its confirmed bookings (the attendance-marking command this table named until #5805 was removed unused in #5767 — see `act-and-presence-blueprint.md` §8). |
| `CorrectAttendanceCommand` | Attendance | Correct a previously marked attendance record. |

---

## 5. Queries

| Query | Owning Context | Description |
|-------|---------------|-------------|
| `GetAvailableSlotsQuery` | Scheduling | Slots with availability for a date range. |
| `GetSlotDetailQuery` | Scheduling | Single slot with capacity and booking count. |
| `GetClientBookingsQuery` | Booking | All bookings for a client, optionally filtered by date. |
| `GetSlotBookingsQuery` | Booking | All bookings for a slot (admin view). |
| `GetCalendarProjectionQuery` | Scheduling | Aggregated slot/booking data for a calendar range. |
| `GetWaitlistPositionQuery` | Booking | Client's current waitlist position for a slot. |
| `GetAttendanceBySlotQuery` | Attendance | All attendance records for a slot. |

---

## 6. Typed Errors

| Key | Context | Meaning |
|-----|---------|---------|
| `scheduling.slot_time_conflict` | Scheduling | Instructor or room already booked. |
| `scheduling.invalid_capacity` | Scheduling | Capacity value is invalid. |
| `scheduling.past_slot_publish_denied` | Scheduling | Cannot publish a slot in the past. |
| `scheduling.slot_not_found` | Scheduling | Slot does not exist for this tenant. |
| `booking.class_is_full` | Booking | No available capacity. |
| `booking.duplicate_booking` | Booking | Client already has a confirmed booking for this slot. |
| `booking.slot_not_published` | Booking | Slot is not in Published state. |
| `booking.cancellation_window_expired` | Booking | Cancellation deadline has passed. |
| `booking.already_cancelled` | Booking | Booking is already in Cancelled state. |
| `schedule.individual_capacity_must_be_one` | Scheduling | An individual slot must have capacity 1 (INV-SCH-006). |
| `schedule.by_invitation_requires_individual` | Scheduling | `ByInvitation` is only for an individual slot (INV-SCH-007). |
| `booking.waitlist_not_offered_for_individual` | Booking | Waitlist join refused on an individual slot — one seat, nothing to queue for. |
| `membership.does_not_cover_individual_session` | Booking | A membership does not draw on an individual session in the first cut; plan-level coverage is #6770. |
| `attendance.already_marked` | Attendance | Attendance record already exists. |
| `attendance.booking_not_confirmed` | Attendance | Cannot mark attendance for non-confirmed booking. |

---

## 7. Tenant Rules

- `Booking`, `WaitlistEntry`, and `AttendanceRecord` are tenant-owned and must carry `TenantId`.
  `ScheduleSlot`'s `TenantId` is nullable (DEC-109/#4952): present iff the slot has a resolved venue
  (hall); null for a venue-less (street/outdoor/pop-up, DEC-107) slot, which is owned directly by a
  practitioner (`SlotOwner.Practitioner`) rather than a tenant. See `TenantOwnershipCoverageTests.DeclaredExceptions`.
- Availability queries are always tenant-scoped.
- Calendar projections are always tenant-scoped.
- Public booking surfaces read availability without authentication but must scope to the tenant identified by slug/domain.
- Cross-tenant slot or booking operations are forbidden.

---

## 8. Read Models and Projections

| Read Model | Source | Purpose |
|-----------|--------|---------|
| `AvailableSlotReadModel` | `ScheduleSlot`, `Booking` counts | Slot list with live availability for booking surfaces. |
| `CalendarProjectionReadModel` | `ScheduleSlot` | Date-range calendar view for studio schedule. |
| `ClientBookingListReadModel` | `Booking` | Client's upcoming and past bookings. |
| `SlotRosterReadModel` | `Booking`, `AttendanceRecord` | Instructor/admin view of confirmed clients and attendance state. |
| `WaitlistPositionReadModel` | `WaitlistEntry` | Client-facing waitlist position. |

Projection rules:
- Availability counts are computed from `Booking` aggregate, not cached separately unless performance requires.
- Calendar projection is rebuilt from published `ScheduleSlot` records.
- Read models are tenant-scoped; cross-tenant projections are forbidden.

---

## 9. Public Exposure Boundaries

| Operation | Exposure | Auth Required |
|-----------|----------|--------------|
| View available slots | Public (tenant-scoped by slug) | No |
| View slot detail | Public (tenant-scoped) | No |
| Create booking | Tenant surface | Yes (client identity) |
| Cancel booking | Tenant surface | Yes (client identity or admin) |
| Mark attendance | Admin/instructor surface | Yes (role-gated) |
| View calendar | Public (tenant-scoped) | No |
| View waitlist position | Tenant surface | Yes (client identity) |

---

## 10. Persistence Impact

- `ScheduleSlots` table: `Id`, `TenantId`, `ClassTypeId`, `InstructorId`, `StartsAt`, `EndsAt`, `Capacity`, `State`, `RecurrenceGroupId?`.
- `Bookings` table: `Id`, `TenantId`, `SlotId`, `ClientId`, `State`, `CreatedAt`, `CancelledAt?`, `CancelledBy?`.
- `WaitlistEntries` table: `Id`, `TenantId`, `SlotId`, `ClientId`, `QueuePosition`, `State`, `CreatedAt`.
- `AttendanceRecords` table: `Id`, `TenantId`, `BookingId`, `SlotId`, `ClientId`, `Status`, `MarkedBy`, `MarkedAt`, `CorrectedAt?`.
- `CalendarProjection` read model: denormalized, rebuilt from `ScheduleSlots`; tenant-partitioned.

---

## 11. Test Focus

- Booking invariants: capacity enforcement, duplicate prevention, cancellation window.
- Waitlist promotion: correct ordering, skip-on-invalid-membership.
- Tenant isolation: slot and booking queries return only current-tenant data.
- Attendance idempotency: re-marking does not create duplicates.
- Availability calculation: consistent under concurrent booking operations.
- Public surface: availability endpoint is scoped to tenant; cross-tenant access is rejected.

---

## M7 Refinement — Instructor Roster & Recurrence (2026-06-16)

Pins the aggregate decisions behind the `InstructorId` / `RecurrenceGroupId`
columns above, for the M7 student feed. Source of truth for the relationship side:
`practitioner-client-relationship-blueprint.md` (TRC-TEACHER-STUDENT-REL-001).
Decisions: DEC-031 (slot↔teacher), DEC-034 (recurrence).

### Instructor attribution (DEC-031)

- New tenant aggregate **`StudioInstructor`** (the studio roster): `Id`,
  `TenantId`, `DisplayName`, `LinkedActorId : PlatformActorId?`. An unregistered
  teacher is a roster entry with `LinkedActorId = null` — fully operational.
- **`ScheduleSlot.InstructorId : StudioInstructorId?`** — a tenant-local FK to the
  roster. The slot stays a Host space-contract; the platform actor (if any) is one
  hop away on `StudioInstructor.LinkedActorId`. No `PlatformActorId` on the slot.
- No separate `InstructorAssignment` aggregate: substitution = change
  `slot.InstructorId` + `SlotInstructorChanged`; "right to teach here" =
  authorization (Active `StudioCollaboration` + scheduling grant).
- `LinkedActorId` is set only with the practitioner's consent (accepting a
  `StudioCollaboration`) — the consent principle, DEC-032.
- **DEC-032 addendum (#4390):** the link is not permanent — `StudioInstructor.Unlink()`
  clears it when the underlying `StudioCollaboration` ends (`CollaborationEnded`), so a
  departed teacher stops being selectable/bookable on the create-class form. The roster
  row itself is never deleted (no delete command exists) and can be re-linked later if the
  same practitioner is re-invited and accepts again.
- **Deferred (#4390):** a host who pre-creates an unlinked placeholder (e.g. via the
  freelance-instructor flow) before inviting the matching practitioner has no way to
  designate "this placeholder is for this invite" — acceptance always resolves via
  `CollaborationActivatedInstructorRosterHandler`'s actor-linked lookup, which only ever
  matches an *already-linked* actor, so it creates a second roster row rather than
  claiming the placeholder. Name-matching was rejected as unsafe (display names are not a
  reliable identity key). A real fix needs a host-visible way to make that designation —
  e.g. an invite-time picker over the tenant's unlinked roster rows — which is a UX/canon
  decision (`docs/ui/pages/practitioner/instructors/spec.md` today explicitly forbids any
  per-row action on this page, "owner decision 2026-07-28 (#3335)") and a corresponding
  `InviteCollaborationCommand` parameter, not a one-file backend change. Left for a
  follow-up Feature rather than folded into this task.

### Who authors the schedule

Studio and teacher unify as **Host-of-tenant** (human-first HF-1). A solo teacher
owns their studio-tenant (`StudioOwner`, rosters self); a collaborating teacher
authors slots within a tenant via Active collaboration + scheduling grant. No
platform-scoped slots; slot creation stays a tenant operation.

### Recurrence (DEC-034) — materialised, not virtual

- `CreateSlotSeries` **creates concrete `ScheduleSlot` instances** (first occurrence + frequency, until a date or a count) linked by
  `RecurrenceGroupId`. The thin `RecurringSchedule` template this section first described was retired (DEC-168): nothing but the demo seed ever created one (matches "each occurrence is an individual slot" above).
- Each occurrence is an ordinary slot: individually bookable, cancellable,
  attributable. Edit one = edit that slot; cancel series = cancel future slots in
  the group. **No RRULE exception engine, no per-occurrence timezone machinery.**

### Slot as pre-signed contract (DEC-040) — extends, does not supersede

The M7 act model (`act-and-presence-blueprint.md`, TRC-ACT-PRESENCE-001) *reads* the
existing slot as a Host-authored pre-signed contract — the Host part (space +
capacity), the named teacher part (`InstructorId`), and the student parts (confirmed
bookings + walk-ins). It adds **no field and no aggregate here**: the slot lifecycle,
capacity, booking, and waitlist above are untouched. A missing participant becomes a
recorded `PartNotFulfilled` on the `Attendance.ActOccurrence` (a fact, never an
auto-penalty), and the legacy `AttendanceMarked` event is preserved via republish on
occurrence seal. See ADR-0012, DEC-039/DEC-040.

## Individual sessions (#6763, TRC-INDIVIDUAL-001)

A one-to-one session is a `ScheduleSlot` of type `Individual`, not a separate aggregate — it reuses the
slot lifecycle, booking and attendance unchanged, and differs in four rules:

- **One seat, no series** — capacity is exactly 1 (INV-SCH-006); `schedule.event_type_series_locked`
  already refuses it inside a series.
- **Named or open** — a slot may be created `ByInvitation` for one student (INV-SCH-007): it is returned by
  no public reader and is not announced to the studio's Telegram groups; the owner's and the instructor's
  views still return it. An unnamed individual slot is listed and booked like any other. `ScheduleCreated` /
  `ScheduleUpdated` do not carry the type or the flag — consumers read the slot.
- **No waitlist** — `WaitlistEntry.Join` (Booking) refuses it with `booking.waitlist_not_offered_for_individual`.
  Booking cannot read the slot's type, so the Web composition root (`BookingEndpoints`, `WaitlistClient`)
  looks it up and passes `SlotIsIndividual` into `JoinWaitlistCommand`; Scheduling owns no waitlist rule.
- **No membership draw** — a membership does not cover an individual session in this cut; the booking page
  states that instead of failing (`membership.does_not_cover_individual_session`). Plan-level coverage: #6770.

Origin: most individual sessions start from a student's `SessionInterestRequest` (TRC-INTEREST-001), which
carries the `SessionFormat` the student chose. Acknowledging it creates nothing — the practitioner is led into
the existing create form, prefilled, and saving it books the student. The hand-off is composed in `src/Web`;
Relationships holds no reference to Scheduling and records only the session id that answers the request.

## Walk-in booking — «Прийшла без запису» (#7328, DEC-211 item 6)

The conductor admits a person who came without a booking, on a class that may already be under way: **one action** that makes a confirmed booking, the presence mark and, when asked, takes the money on the spot. «A payment is always bound to a booking» holds. It is **composed in Web** (`WalkInAdmissionClient`), not by one module calling another; Booking, CRM, Attendance and Payments each keep their own `DbContext`, so the guarantee is **order plus compensation**, not one transaction.

- **Booking.** `Booking.CreateForWalkIn` skips only the «class already started» guard of `Create`. It keeps suspension, the instructor rule, slot-open, and (through `Confirm`) capacity and duplicates; it is never a trial; the email/phone-confirmation gates and the public-intake switch are self-service concerns and do not apply (**owner, 2026-10-17: a walk-in through the cabinet is always allowed — `tenantBookingClosed` closes self-service only**). The booking states `Source = WalkIn` (aggregate, `BookingCreated`, column `source`, ordinal, default 0 = `SelfService`).
- **Compensation.** If the presence mark is refused after the booking was made, `Booking.CancelBecauseWalkInAdmissionFailed` withdraws it: window-free, only for a booking of `Source = WalkIn` confirmed within 5 minutes (otherwise `booking.walk_in_rollback_not_allowed`), idempotent, with its own reason `walk_in_admission_failed`. Money is taken **last**, so a payment can never exist without its booking; a refused payment leaves the person booked and present with the unpaid mark.
- **Presence stays `CommitKind.WalkIn`**, not `Booked`: a `Booked` part would hand the conductor trust edges for a booking they made a moment ago. Walk-in trust edges stay dormant until the person confirms.
- **Payment is on the booking's order** (`WalkInBookingMatch`, keyed by the CRM client); `ClassPaymentSubject.WalkIn(partId)` stays only for a walk-in with no booking (the phone door, #6362). The roster shows one row per person.
- **Notifications.** A walk-in is not told «you are booked» (a `Source` fact on `BookingCreated`; Notifications decides); the rollback reason tells nobody. **Owner, 2026-10-17: the host's «нова запис» notification is also suppressed for a walk-in — the host admitted it themselves.** (Not yet built: the first PR suppressed only the client's message, #7908; the host's handler follows.)
- **Payment is not presence** (owner, 2026-10-17). A payment — online or cash — does **not** mark a person present. Presence is set by the conductor or confirmed by the person (D20-T4). So the online payment of a booked walk-in, which settles the booking's order rather than the part's, does not corroborate the part, and that is **right and stays**. The screen states it in one line of its spec.
- **A booking left without a presence mark after a process death** (owner, 2026-10-17): **no auto-rollback — money may be involved.** A follow-up task **(P2)** looks for `Source = WalkIn` bookings with no presence mark 10 minutes after creation and creates the host an `ActionItem` «Walk-in без відмітки» with the actions «Відмітити · Скасувати». **Built (#7921, layer 1):** `WalkInUnmarkedItemSweeper` (a one-minute clock, dark behind `Release.Attendance.WalkInUnmarkedItem`) opens one `ActionItemType.WalkInUnmarked` per booking for the space, deadline = the end of the class, and closes it when the person is marked present or the booking is no longer Confirmed. «Скасувати» is the host's own cancel, **not** `CancelBecauseWalkInAdmissionFailed` — that one answers only within 5 minutes of the confirmation, and this item exists after 10. **Layer 2 (#7921, boards `ActualWalkInUnmarked` / `ActualWalkInUnmarkedSheet`):** the row «Олена · без відмітки · Відмітити» and its sheet; `WalkInUnmarkedClient` answers both — «Відмітити» writes a `CommitKind.WalkIn` presence mark (the conductor gate of the admission), «Скасувати запис» is `Booking.CancelBecauseWalkInLeftUnmarked` (same reason `walk_in_admission_failed`, no five-minute window). Both are refused unless the caller administers the space and an open item names the booking.

## References

- [Domain Design Process](../domain-design-process.md)
- [Bounded Contexts](../../domain/bounded-contexts.md)
- [First Vertical Slice Blueprint](first-vertical-slice-blueprint.md)
- [Notification Pipeline Blueprint](notification-pipeline-blueprint.md)
- [Teacher↔Student Relationship & Student Feed Blueprint](practitioner-client-relationship-blueprint.md)
