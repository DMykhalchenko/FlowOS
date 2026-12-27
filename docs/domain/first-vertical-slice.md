# First Vertical Slice — Domain Model

## Purpose

This document is the source-of-truth domain design for the first FlowOS implementation slice.

The slice proves module boundaries, tenant isolation, command/query model, event-driven cross-module flow, and testing strategy before broader platform rollout.

**Business chain:**

```
Tenant
  ↓
Client
  ↓
Schedule
  ↓
Booking
  ↓
Attendance
  ↓
Membership usage
  ↓
Notification
```

**Trace coverage:** TRC-001, TRC-003, TRC-004, TRC-005, TRC-006, TRC-007, TRC-009

**Target milestone:** M1 — Core Operations MVP

**Parent epic:** #68

---

## 1. Bounded Contexts

The slice spans seven bounded contexts. Each context owns its domain model and communicates with others only through published events or explicit application-level contracts. No direct cross-module domain coupling is permitted.

| Context | Module Path | Slice Role |
|---|---|---|
| Platform / Tenancy | `Modules/Platform` | Establishes the tenant boundary. All downstream contexts inherit `TenantId`. |
| CRM | `Modules/CRM` | Creates and manages the Client profile scoped to a tenant. |
| Scheduling | `Modules/Scheduling` | Defines class types, schedules, and bookable slots. |
| Booking | `Modules/Booking` | Manages reservation lifecycle and waitlist. |
| Attendance | `Modules/Attendance` | Records presence or no-show outcome per booking. |
| Memberships | `Modules/Memberships` | Consumes visit entitlement on confirmed attendance. |
| Notifications | `Modules/Notifications` | Delivers communications to clients on business events. |

**Interaction rule:** modules communicate by consuming each other's domain events through the transactional outbox — an `IOutboxEventHandler` registered for the event type ([`domain-event-outbox.md`](../architecture/domain-event-outbox.md)). No module calls another module's internal domain or application directly.

> This rule said "via Wolverine message handlers" until #4747. Wolverine was never adopted (**zero** references in `src/`); the outbox of OQ-003 below is what shipped.

---

## 2. Ubiquitous Language

The following terms are canonical within this slice. Use these names in code, tests, and documentation.

| Term | Definition |
|---|---|
| **Tenant** | A studio or business operating on the FlowOS platform. All tenant-owned data is scoped to a `TenantId`. |
| **Client** | A person who attends classes at a studio. Distinct from `User` (authentication identity) and `Lead` (unconverted prospect). |
| **User** | An authenticated identity. May be bound to a Client, Instructor, or platform role. Not the same as Client. |
| **Lead** | An unconverted prospect in CRM. A Lead becomes a Client on conversion. |
| **Instructor** | A person who delivers classes. Referenced in scheduling and attendance context. |
| **Schedule** | A tenant-owned collection of class definitions and time slots. |
| **ScheduleSlot** | A single bookable class occurrence with capacity, time range, instructor, and type. |
| **Booking** | A Client's reservation for a ScheduleSlot. Holds lifecycle state: Requested, Confirmed, Cancelled, Completed. |
| **Waitlist** | A queue of unfulfilled booking requests for a full ScheduleSlot. Promoted in priority order. |
| **Attendance** | The recorded outcome for a Client-Booking on a given class session. Outcome: Present or NoShow. |
| **AttendanceRecord** | The aggregate that holds the attendance outcome for one Booking/session combination. |
| **Membership** | A Client entitlement product with a validity period and visit allowance. |
| **MembershipPlan** | The template defining rules (visit count, validity duration, pricing) from which a Membership is issued. Named `MembershipType` in earlier drafts; that name was never implemented. |
| **VisitConsumption** | The act of decrementing a Membership's remaining visits upon a confirmed Present attendance record. |
| **Notification** | A message delivered to a Client (or operator) via a configured channel in response to a business event. |
| **Channel** | A delivery medium for notifications: Email, SMS, Telegram, Push. Configuration is tenant-owned. |
| **TenantId** | The stable identifier that scopes all tenant-owned resources. Must be present on all commands, queries, events, and persistence rows in this slice. |

---

## 3. Business Workflow

### 3.1 Tenant Onboarding

> Trace: TRC-001

**Trigger:** Platform operator or self-registration initiates tenant creation.

**Actor:** Platform admin or authorized studio owner.

**Preconditions:** Tenant slug/key is unique on the platform.

**Steps:**

1. Tenant record is created in Draft state with initial metadata.
2. Operator configures minimum required settings (notification channels, timezone, branding basics).
3. Tenant is activated and enters operational state.

**State transitions:** `Draft → Configured → Active`

**Events emitted:** `TenantCreated`, `TenantSettingsConfigured`, `TenantActivated`

**Failure cases:**
- Duplicate slug → `tenant.already_exists`
- Settings incomplete at activation → `tenant.settings_incomplete`
- Suspended tenant attempts transactional flow → `tenant.suspended`

---

### 3.2 Client Lifecycle

> Trace: TRC-003

**Trigger:** Studio admin creates a Client directly, or a Lead is converted.

**Actor:** Studio admin or receptionist.

**Preconditions:** Tenant is active. Client identity key is unique per tenant.

**Steps:**

1. Client profile created with tenant-scoped identity.
2. Client can be assigned a Membership or proceed to Book without one (policy-dependent).
3. Client progresses through booking, attendance, and membership usage workflows below.

**State transitions:** `Client: Created`

**Events emitted:** `ClientCreated`

**Failure cases:**
- Duplicate client identity per tenant → `crm.client_duplicate`
- Tenant inactive → `tenant.suspended`

---

### 3.3 Scheduling Lifecycle

> Trace: TRC-004

**Trigger:** Studio admin creates a schedule and defines class slots.

**Actor:** Studio admin.

**Preconditions:** Tenant is active. Instructor exists and is available.

**Steps:**

1. Schedule is created as an organizational container (e.g., weekly timetable, seasonal program).
2. ScheduleSlots are created with time range, capacity, class type, and assigned instructor.
3. Slot is opened for booking, making it visible and reservable by clients.

**State transitions:** `ScheduleSlot: Draft → Open`

**Events emitted:** `ScheduleCreated`, `InstructorAssigned`, `BookingOpened`

**Failure cases:**
- Invalid time range → `schedule.slot_invalid_time_range`
- Slot opened on cancelled class → `schedule.class_cancelled`
- Instructor unavailable → `schedule.instructor_unavailable`

---

### 3.4 Booking Lifecycle

> Trace: TRC-005

**Trigger:** Client requests a reservation for an open slot.

**Actor:** Client (self-service) or receptionist (on behalf of client).

**Preconditions:** Tenant active. Slot is open and not cancelled. Client is eligible. Slot has remaining capacity.

**Steps:**

1. Booking request is created. Capacity is checked.
2. If slot has capacity: Booking is confirmed.
3. If slot is full: a WaitlistEntry is created.
4. When a confirmed booking is cancelled, the next Waitlist entry is promoted.
5. Attendance is marked (Present or NoShow) in the Attendance context; the booking itself does not change state (`BookingStatus` has no completed value, AUD-BOOK-008).

**State transitions:** `Booking: Requested -> Confirmed -> Cancelled` or `WaitlistEntry: (none) -> Queued -> Promoted`

**Events emitted:** `BookingCreated`, `BookingConfirmed`, `BookingCancelled`, `WaitlistEntryCreated`, `WaitlistPromoted`

**Failure cases:**
- Slot full and no waitlist policy → `booking.class_is_full`
- Duplicate active booking per client-slot → `booking.duplicate_active_booking`
- Cancellation past window → `booking.cancellation_window_expired`
- Tenant suspended → `tenant.suspended`

---

### 3.5 Attendance Lifecycle

> Trace: TRC-006

**Trigger:** Instructor or receptionist marks class outcome for booked clients.

**Actor:** Instructor or receptionist.

**Preconditions:** Class session exists. Booking is in Confirmed state.

**Steps:**

1. For each booked client: attendance is marked as Present or NoShow.
2. A Present outcome triggers `AttendanceMarked` event.
3. The Memberships module handles `AttendanceMarked` to trigger visit consumption (see §3.6).
4. A NoShow outcome records `NoShowRecorded` without triggering visit consumption.
5. Attendance may be administratively removed if marked in error, emitting `AttendanceRemoved`.

**State transitions:** `AttendanceRecord: Pending → Present | NoShow`

**Events emitted:** `AttendanceMarked`, `NoShowRecorded`, `AttendanceRemoved`

**Failure cases:**
- Already marked → `attendance.already_marked`
- Conflicting final outcome → `attendance.invalid_state_transition`

---

### 3.6 Membership Usage

> Trace: TRC-007

**Position in chain:** Membership usage sits between Attendance and Notification. It is triggered by `AttendanceMarked` (Present status) and produces `VisitConsumed`, which Notification may subscribe to.

**Trigger:** `AttendanceMarked` event with `Present` status consumed by Memberships module handler.

**Actor:** System (automatic, event-driven).

**Preconditions:** Client has an active, non-frozen, non-expired Membership with remaining visits. Attendance record is Present.

**Steps:**

1. Memberships handler receives `AttendanceMarked`.
2. Active membership is resolved for the client/tenant.
3. `ConsumeVisit` command is executed with idempotency key `TenantId + AttendanceId + MembershipId`.
4. Remaining visits decremented by 1.
5. `VisitConsumed` event is emitted.
6. If no eligible membership exists or visits are exhausted: behavior per open question OQ-001 (see §11).

**State transitions:** `Membership: remaining visits decremented by 1`

**Events emitted:** `VisitConsumed`

**Failure cases:**
- Membership expired → `membership.expired`
- Membership frozen → `membership.frozen`
- Visits exhausted → `membership.visits_exhausted`
- No active membership → deferred to open question OQ-001

---

### 3.7 Notification Lifecycle

> Trace: TRC-009

**Trigger:** Business events from earlier steps in the chain (BookingConfirmed, BookingCancelled, AttendanceMarked, VisitConsumed, etc.).

**Actor:** System (event-driven via application handler or outbox pattern).

**Preconditions:** Notification channel configured for tenant. Recipient has valid contact reference. No duplicate delivery for same idempotency key.

**Steps:**

1. Business event triggers `RequestNotification` command in Notifications context.
2. Delivery resolves the recipient and channel and dispatches to the configured provider.
3. The outcome is recorded (`NotificationSent`, `NotificationFailed` or `NotificationUndeliverable` — no address on this channel).
4. Failed notifications are retried per retry policy; an operator may retry or discard one.

**State transitions:** `Notification: Requested → Sent | Failed | Undeliverable`

**Events emitted:** `NotificationRequested`, `NotificationSent`, `NotificationFailed`, `NotificationUndeliverable`

**Failure cases:**
- Channel not configured → `notification.channel_not_configured`
- Duplicate delivery attempt → `notification.duplicate_request`

---

## 4. Aggregate Roots

| Aggregate | Owning Context | Responsibility |
|---|---|---|
| `Tenant` | Platform / Tenancy | Tenant identity, settings, and operational state. |
| `Client` | CRM | Client profile scoped to tenant. |
| `ClassSchedule` | Scheduling | Schedule container and slot management. |
| `ScheduleSlot` | Scheduling | Single bookable class occurrence with capacity and time. |
| `Booking` | Booking | Reservation lifecycle and state machine. |
| `Waitlist` | Booking | Ordered queue of unfulfilled booking requests for a slot. |
| `AttendanceRecord` | Attendance | Outcome record for a single client-booking-session. |
| `Membership` | Memberships | Client entitlement with validity period and visit balance. |
| `NotificationRequest` | Notifications | Delivery intent and state lifecycle for a single notification. |

**Aggregate design rules for this slice:**

- Aggregate methods express business behavior. No public setters on meaningful state fields.
- Invariants are enforced inside aggregate methods.
- Events are emitted from state transitions within or immediately after aggregate method calls.
- Aggregates do not call each other directly.

---

## 5. Entities and Value Objects

### Entities (identity-carrying, not aggregate roots)

| Entity | Owning Aggregate | Notes |
|---|---|---|
| `WaitlistEntry` | Waitlist | Individual queued booking request within a slot's waitlist. |
| `MembershipVisitEntry` | Membership | Ledger entry recording one visit consumption against an attendance record. |
| `NotificationAttempt` | NotificationRequest | Individual delivery attempt with outcome and timestamp. |

### Value Objects (defined by value, no lifecycle identity)

| Value Object | Used In | Purpose |
|---|---|---|
| `TenantId` | All tenant-owned aggregates | Scoping key. Typed wrapper, not raw Guid. |
| `ClientId` | CRM, Booking, Attendance, Memberships, Notifications | Typed identifier preventing cross-domain ID confusion. |
| `SlotId` | Scheduling, Booking, Attendance | Typed slot reference. |
| `BookingId` | Booking, Attendance | Typed booking reference. |
| `MembershipId` | Memberships | Typed membership reference. |
| `DateRange` | Scheduling, Memberships | Start/end UTC pair with validity assertions. |
| `SlotCapacity` | Scheduling, Booking | Remaining/total capacity with comparison behavior. |
| `ChannelType` | Notifications | Enum-backed value type for notification channel. |
| `TemplateKey` | Notifications | Stable string key identifying a notification template. |
| `IdempotencyKey` | Memberships, Notifications | Composite key preventing duplicate processing. |

---

## 6. Domain Events

Events in this slice with their producing context and primary consumers.

### Platform / Tenancy

| Event | Producer | Primary Consumers |
|---|---|---|
| `TenantCreated` | Platform | CRM, Scheduling, Notifications, Identity |
| `TenantActivated` | Platform | Scheduling, Notifications |
| `TenantSettingsConfigured` | Platform | Notifications, Payments |

### CRM

| Event | Producer | Primary Consumers |
|---|---|---|
| `ClientCreated` | CRM | Booking, Memberships, Notifications |

### Scheduling

| Event | Producer | Primary Consumers |
|---|---|---|
| `ScheduleCreated` | Scheduling | Booking |
| `BookingOpened` | Scheduling | Booking, Public/Website |
| `ClassCancelled` | Scheduling | Booking, Notifications |

### Booking

| Event | Producer | Primary Consumers |
|---|---|---|
| `BookingCreated` | Booking | Attendance, Notifications |
| `BookingConfirmed` | Booking | Notifications |
| `BookingCancelled` | Booking | Attendance, Notifications |
| `WaitlistEntryCreated` | Booking | Notifications |
| `WaitlistPromoted` | Booking | Notifications |

### Attendance

| Event | Producer | Primary Consumers |
|---|---|---|
| `AttendanceMarked` | Attendance | **Memberships** (visit consumption), Notifications |
| `NoShowRecorded` | Attendance | Notifications |
| `AttendanceRemoved` | Attendance | Memberships (reversal), Analytics |

### Memberships

| Event | Producer | Primary Consumers |
|---|---|---|
| `VisitConsumed` | Memberships | Notifications, Analytics |
| `MembershipActivated` | Memberships | Booking, Notifications |
| `MembershipSuspended` | Memberships | Booking, Notifications |
| `MembershipResumed` | Memberships | Booking, Notifications |

### Notifications

| Event | Producer | Primary Consumers |
|---|---|---|
| `NotificationRequested` | Notifications | Integrations |
| `NotificationSent` | Notifications | CRM timeline, Analytics |
| `NotificationFailed` | Notifications | Analytics, Operations |
| `NotificationUndeliverable` | Notifications | — (not a delivery failure) |

**All events in this slice must include `TenantId`.** (INV-X-003)

---

## 7. Commands and Queries

### Platform / Tenancy

**Commands:** `ActivateTenant`, `SuspendTenant`, `UpdateStudioSettings` (a tenant is created by studio provisioning in the host, not by a command)


### CRM

**Commands:** `CreateClient`, `UpdateClientProfile`

**Queries:** `GetClient`, `SearchClients`


### Scheduling

**Commands:** `CreateScheduleSlot`, `OpenSlotForBooking`, `CancelSlot`

**Queries:** `GetTenantSchedule`, `GetSlotsByIds`, `GetSlotForEdit`


### Booking

**Commands:** `CreateBooking`, `CancelBooking`, `JoinWaitlist`, `LeaveWaitlist`, `PromoteFromWaitlist`

**Queries:** `GetBookingById`, `GetClientBookings`, `GetSlotBookings`, `GetClientWaitlistEntry`, `GetWaitlistPosition`, `GetSlotWaitlist`


### Attendance

**Commands:** `OpenActOccurrence`, `RecordStudentPresent`, `RecordPartNotFulfilled`, `MarkAllPresent`, `SealActOccurrence`

**Queries:** `GetActOccurrence`, `FindOccurrenceBySlot`, `GetStudentMarkOnSlot`, `GetStudentVisitsInTenant` (also the roster's «вперше», together with the client's earlier bookings, #7330)


### Memberships

**Commands:** `CreateMembership`, `ConsumeVisit`

**Queries:** `GetActiveMembership`, `GetClientMemberships`

**`ConsumeVisit` idempotency key:** `TenantId + AttendanceId + MembershipId`


### Notifications

**Commands:** `RequestNotification`, `MarkNotificationSent`, `MarkNotificationFailed`, `MarkNotificationUndeliverable`, `OperatorNotificationAction` (retry now or discard)

**Queries:** `GetPendingNotifications`, `ListFailedNotificationsForOperator`

---

### First Slice Priority Set

Minimum commands/queries required to prove the slice end-to-end:

| Priority | Command/Query | Context |
|---|---|---|
| 1 | studio provisioning (host) | Platform |
| 2 | `ActivateTenant` | Platform |
| 3 | `UpdateStudioSettings` | Platform |
| 4 | `CreateClient` | CRM |
| 5 | `CreateScheduleSlot` | Scheduling |
| 6 | `OpenSlotForBooking` | Scheduling |
| 7 | `CreateBooking` | Booking |
| 8 | `RecordStudentPresent` | Attendance |
| 9 | `ConsumeVisit` | Memberships |
| 10 | `RequestNotification` | Notifications |
| Q1 | `GetTenantSchedule` | Scheduling |
| Q2 | `GetClientBookings` | Booking |
| Q3 | `GetActOccurrence` | Attendance |
| Q4 | `GetActiveMembership` | Memberships |

---

## 8. Typed Errors

All error codes are stable, non-localized strings. Domain and application layers return codes only. Localization to user-facing text (`uk-UA` by default) happens at API/UI layer. (INV-X-002)

### Platform / Tenancy

| Code | Condition |
|---|---|
| `tenant.already_exists` | Duplicate tenant slug/key at creation. |
| `tenant.settings_incomplete` | Activation attempted before required settings configured. |
| `tenant.suspended` | Transactional command attempted on suspended tenant. |
| `tenant.isolation_violation` | Cross-tenant data access detected. (Critical — should never surface to client.) |

### CRM

| Code | Condition |
|---|---|
| `crm.client_duplicate` | Client identity key not unique per tenant. |
| `crm.client_not_found` | Client does not exist in tenant scope. |

### Scheduling

| Code | Condition |
|---|---|
| `schedule.slot_invalid_time_range` | Slot time window is invalid or corrupt. |
| `schedule.class_cancelled` | Attempt to open booking on cancelled slot. |
| `schedule.slot_not_found` | Referenced slot does not exist in tenant scope. |

### Booking

| Code | Condition |
|---|---|
| `booking.class_is_full` | Confirmed bookings at capacity. (Critical — capacity invariant.) |
| `booking.duplicate_active_booking` | Client already has active booking for same slot. |
| `booking.cancellation_window_expired` | Cancellation attempted after allowed window. |
| `booking.membership_invalid` | Membership check failed at booking time (if enforced in this slice). |
| `booking.invalid_transition` | Booking state machine transition not allowed. |

### Attendance

| Code | Condition |
|---|---|
| `attendance.already_marked` | Attendance record already finalized for this booking. |
| `attendance.invalid_state_transition` | Conflicting outcome attempted (Present and NoShow simultaneously). |
| `attendance.record_not_found` | Referenced attendance record not found. |

### Memberships

| Code | Condition |
|---|---|
| `membership.expired` | Membership validity period ended. |
| `membership.frozen` | Membership is in frozen state. |
| `membership.visits_exhausted` | No remaining visits on membership. |
| `membership.not_found` | No active membership resolvable for client. |

### Notifications

| Code | Condition |
|---|---|
| `notification.channel_not_configured` | Required channel not configured for tenant. |
| `notification.duplicate_request` | Idempotency key already processed. |

### Cross-Cutting

| Code | Condition |
|---|---|
| `tenant.isolation_violation` | Tenant A accessing Tenant B data. (INV-X-001) |
| `error.localization_boundary_violation` | Localized text leaked from domain/application layer. (INV-X-002) |
| `event.tenant_id_missing` | Tenant-owned event emitted without `TenantId`. (INV-X-003) |
| `audit.required_event_missing` | Critical transition missing audit signal. (INV-X-004) |

---

## 9. Tenant Rules

Tenant isolation is a release gate for M1. (INV-X-001)

### Mandatory rules for every context in this slice

1. **Every tenant-owned command and query must carry `TenantId` from a trusted resolution source** (middleware/context, not client-supplied claim without verification). References: #73, #84.

2. **Every tenant-owned aggregate must store `TenantId` as a non-nullable, immutable field** set at creation and never changed.

3. **Every tenant-scoped query must filter by `TenantId` before returning results.** A query that returns cross-tenant data is a Critical invariant violation.

4. **Every tenant-owned domain and integration event must include `TenantId` in its payload.** (INV-X-003)

5. **Suspended tenant check must be enforced at transactional command boundaries** for Booking, Attendance, Membership consumption, and Notification. (INV-TEN-002, INV-BKG-002)

6. **Tenant context propagation through background jobs and event handlers** must be explicitly resolved from the event payload `TenantId`, not from ambient request context. See #73/#84 for tenant context propagation baseline.

### Per-context tenant rules

| Context | Tenant Rule |
|---|---|
| Platform | `Tenant.Id` is the root scope key. Only platform roles may create or activate tenants. |
| CRM | `Client.TenantId` is immutable. `SearchClients` always filters by requesting `TenantId`. |
| Scheduling | `ClassSchedule.TenantId` and `ScheduleSlot.TenantId` are immutable. Public schedule queries include tenant scope filter. |
| Booking | `Booking.TenantId` immutable. `BookingCreated` event carries `TenantId`. Capacity enforcement is tenant-scoped. |
| Attendance | `AttendanceRecord.TenantId` immutable. Cross-slot attendance reads must be tenant-filtered. |
| Memberships | `Membership.TenantId` immutable. `ConsumeVisit` must verify membership and attendance belong to the same tenant. |
| Notifications | Channel configuration is tenant-owned. Notification dispatch must use tenant-resolved channel credentials. |

### Tenant role access summary

| Role | Scope | Permitted actions in this slice |
|---|---|---|
| `PlatformOwner` / `PlatformAdmin` | Platform | Create/activate tenants, configure platform settings. |
| `StudioOwner` / `StudioAdmin` | Tenant | Configure settings, manage clients, schedules, memberships, view all bookings. |
| `Instructor` | Tenant | Mark attendance for assigned slots. View assigned schedule. |
| `Receptionist` | Tenant | Create/cancel bookings on behalf of clients. Mark attendance. |
| `Client` | Tenant (own data) | Request/cancel own bookings. View own attendance and membership. |

---

## 10. Persistence, API, and UI Impact

> These are downstream consequences of the domain model above, not design starting points.
> No EF migrations, CRUD screens, or direct table APIs are specified here.

### Persistence implications

Each aggregate maps to a module-owned persistence unit (DbContext per module, schema per module, per `docs/architecture/persistence-strategy.md`).

| Aggregate | Persistence notes |
|---|---|
| `Tenant` | Platform schema. `TenantId` is the root primary key. `Status`, `Settings` as owned type or JSONB. |
| `Client` | CRM schema. Unique index `uq_clients_tenant_email` on `(tenant_id, email)` and partial unique index `uq_clients_tenant_linked_actor` on `(tenant_id, linked_actor_id)` enforce INV-CRM-002. |
| `ClassSchedule` / `ScheduleSlot` | Scheduling schema. Slot capacity as typed value, not raw int. `TenantId` on both rows. |
| `Booking` / `Waitlist` | Booking schema. Optimistic concurrency on capacity check rows to prevent oversell. Unique constraint on `(TenantId, ClientId, SlotId, ActiveStatus)` to enforce INV-BKG-003. |
| `AttendanceRecord` | Attendance schema. Unique constraint on `(TenantId, BookingId)` to enforce INV-ATT-001. |
| `Membership` | Memberships schema. Visit ledger entries as child rows with `AttendanceId` foreign reference for idempotency key. |
| `NotificationRequest` | Notifications schema. Idempotency key index on `(TenantId, CorrelationId, Channel)` to enforce INV-NTF-001. |

EF Core migrations are owned per module. Schema-per-module isolates migration history. No cross-module table writes.

### API implications

API endpoints must follow workflow semantics, not expose tables. Examples:

```
POST /api/bookings              → RequestBooking
POST /api/bookings/{id}/confirm → ConfirmBooking
POST /api/bookings/{id}/cancel  → CancelBooking
POST /api/attendance/mark       → MarkAttendance
GET  /api/schedule              → GetSchedule (tenant-scoped)
GET  /api/clients/{id}/bookings → GetClientBookings
```

All endpoints require resolved `TenantId` from middleware/token claim.

### UI implications

Blazor UI should surface workflow actions, not table editors:

- Schedule view → select slot → Book action
- Instructor attendance screen → mark Present / NoShow per client
- Client profile → active membership status and remaining visits
- Admin → membership usage history

No direct entity-editing screens for this slice. Business behavior drives UI shape.

---

## 11. Open Questions

These questions are captured to prevent ambiguity from blocking implementation planning. Each is assigned an ID for tracking.

| ID | Question | Impact area | Default assumption for M1 |
|---|---|---|---|
| OQ-001 | If a Client has no active Membership when attendance is marked Present, should the system: (a) silently succeed and emit `AttendanceMarked` without visit consumption, (b) fail the attendance marking command, or (c) allow attendance but log an unresolved consumption? | Memberships, Attendance | **Assume (a)** — attendance proceeds, visit consumption silently skipped, no error surfaced to instructor. Revisit before M2 Memberships. |
| OQ-002 | Should `CreateBooking` check membership eligibility at request time, confirmation time, or only at attendance time in M1? | Booking, Memberships | **Assume confirmation time** — membership check happens when `ConfirmBooking` is called, not at initial request. |
| OQ-003 | Should `Notification` be triggered directly from domain events via Wolverine handlers, or must an Outbox pattern baseline be in place before M1 notification delivery? | Notifications, Infrastructure | ~~**Assume direct Wolverine handler** for M1 baseline. Outbox durability is a follow-up in #26.~~ **ANSWERED THE OTHER WAY** (#2544 / ADR-0015): the outbox shipped and Wolverine never did. The assumption is struck rather than deleted — this table records what was assumed at M1 planning, and an open question quietly rewritten to its answer stops being evidence of anything. |
| OQ-004 | Should M1 include `CreateMembership` as a full user-initiated command, or only support a pre-seeded/fixture membership per client for slice validation purposes? | Memberships | **Assume fixture/seed for M1 slice validation** — `CreateMembership` full flow is M2. |
| OQ-005 | Does a booking-completion step need an explicit command, or is it automatically transitioned when `AttendanceMarked` is processed? | Booking, Attendance | ~~**Assume auto-transition** — Booking context listens to `AttendanceMarked` and completes the booking lifecycle.~~ **ANSWERED THE OTHER WAY** (AUD-BOOK-008): neither exists. `BookingStatus` has no completed value, and Booking has no completion command or event; attendance is recorded by the Attendance context alone and the booking stays `Confirmed`. Struck rather than deleted for the same reason as OQ-003. |

---

## 12. Implementation Follow-up References

The following open issues are the planned implementation areas that this document unblocks:

| Issue | Area | Notes |
|---|---|---|
| #23 | Scheduling aggregate and class availability | Slice design confirmed aggregate boundaries in §4. |
| #24 | Booking lifecycle with capacity and cancellation | Booking aggregate and invariants documented in §4 and §8. |
| #25 | Attendance marking with idempotency | Attendance aggregate and INV-ATT-001/002 in §4, §8. |
| #26 | Notification request/sent/failure pipeline baseline | Notification aggregate and OQ-003 in §4, §8, §11. |
| #73 | Tenant context propagation baseline | Tenant rules in §9 define what must be implemented. |
| #84 | Tenant isolation test suite / related | Tenant rules §9 define test targets. |
| #71 | Related (Membership usage baseline) | ConsumeVisit command contract defined in §7. |
| #74 | Related | See parent epic #68 for full context. |

---

## 13. Traceability Summary

| Trace ID | Workflow | Slice section |
|---|---|---|
| TRC-001 | Tenant Onboarding Lifecycle | §3.1, §4, §6, §7, §8, §9 |
| TRC-003 | Client Lifecycle | §3.2, §4, §6, §7, §8 |
| TRC-004 | Scheduling Lifecycle | §3.3, §4, §6, §7, §8 |
| TRC-005 | Booking Lifecycle | §3.4, §4, §6, §7, §8 |
| TRC-006 | Attendance Lifecycle | §3.5, §4, §6, §7, §8 |
| TRC-007 | Membership Usage | §3.6, §4, §6, §7, §8 |
| TRC-009 | Notification Lifecycle | §3.7, §4, §6, §7, §8 |

**Invariants covered:**
INV-TEN-001, INV-TEN-002, INV-TEN-003, INV-CRM-002, INV-SCH-001, INV-SCH-002, INV-BKG-001, INV-BKG-002, INV-BKG-003, INV-BKG-004, INV-ATT-001, INV-ATT-002, INV-MEM-001, INV-MEM-002, INV-MEM-003, INV-NTF-001, INV-NTF-002, INV-X-001, INV-X-002, INV-X-003, INV-X-004

**Events documented:** TenantCreated, TenantActivated, TenantSettingsConfigured, ClientCreated, ScheduleCreated, BookingOpened, ClassCancelled, BookingCreated, BookingConfirmed, BookingCancelled, WaitlistEntryCreated, WaitlistPromoted, BookingCompleted, AttendanceMarked, NoShowRecorded, AttendanceRemoved, VisitConsumed, MembershipActivated, MembershipSuspended, MembershipResumed, NotificationRequested, NotificationSent, NotificationFailed
