# First Vertical Slice Domain Blueprint (M1 Core Operations MVP)

## Problem statement

FlowOS needs a single domain-first vertical slice that proves tenant-safe core studio operations before broad module implementation starts. Without a canonical slice blueprint, implementation risks drifting into CRUD-first design, weak aggregate boundaries, and inconsistent tenant/event rules.

This blueprint is the architecture baseline for issue #99 and unblocks first-slice implementation work, especially tenant context propagation (#73).

## Chosen vertical slice

```text
Tenant -> Client -> Schedule Slot -> Booking -> Attendance -> Membership Usage -> Notification Request
```

Why this slice:
- validates the highest-risk M1 business chain early
- exercises cross-context event flow without direct module coupling
- proves tenant isolation, typed errors, and auditability on real operations

Traceability:
- Primary Trace ID: `TRC-001` (from #99)
- Supporting issue alias (only if needed for local references): `TRC-M1-FIRST-VERTICAL-SLICE`

## Ubiquitous language (slice scope)

- Tenant: studio/business boundary in platform
- Client: tenant-owned studio customer profile
- Schedule Slot: bookable class occurrence with capacity and start/end time
- Booking: reservation intent/lifecycle for one client and one slot
- Attendance Record: participation outcome for booked class
- Membership: entitlement used to consume visits
- Notification Request: tenant-scoped communication intent from domain events

## 1. Bounded context

Primary owning context for this blueprint:
- `Core Operations Slice` (cross-context orchestration blueprint, not a runtime module)

Participating bounded contexts and ownership:
- Platform / Tenancy: tenant lifecycle and active/suspended gating
- CRM: client identity/profile
- Scheduling: slot publication and capacity baseline
- Booking: booking lifecycle and cancellation policy
- Attendance: attendance outcome lifecycle
- Memberships: visit entitlement consumption policy
- Notifications: notification request and delivery lifecycle

Boundary rule:
- each context owns its aggregate and invariants
- cross-context communication uses events/contracts only
- no direct cross-context entity mutation

## 2. Business workflow

Trigger:
- client (or receptionist) requests a booking for a published schedule slot

Happy path:
1. Tenant is active and tenant context is resolved.
2. Client exists in CRM for same tenant.
3. Scheduling exposes a bookable slot with available capacity.
4. Booking is requested and confirmed.
5. Attendance is marked as `Present`.
6. Membership usage is consumed for that attendance correlation.
7. Notification request is created for confirmation/follow-up.

Alternative paths:
- Slot full -> booking waitlisted/rejected by policy.
- Cancellation inside allowed window -> booking cancelled and capacity released.
- Attendance marked as `NoShow` -> no visit consumption or different policy branch.

Failure cases:
- `tenant.suspended`
- `tenant.isolation_violation`
- `booking.class_is_full`
- `booking.cancellation_window_expired`
- `attendance.already_marked`
- `membership.expired` / `membership.frozen` / `membership.visits_exhausted`
- `notification.channel_not_configured`

## 3. Aggregate root and boundaries

Primary slice aggregate root:
- `Booking` (Booking context)

Rationale:
- the slice business transaction starts with booking intent and coordinates downstream facts
- booking enforces key invariants (capacity, duplicate active booking, cancellation window)
- attendance/membership/notification consume booking facts through events

Related aggregate roots by context:
- Platform: `Tenant`
- CRM: `Client`
- Scheduling: `Schedule` (slot sub-entity)
- Attendance: `AttendanceRecord`
- Memberships: `Membership`
- Notifications: `NotificationRequest`

Cross-aggregate rule:
- no aggregate reads another aggregate's mutable state directly across module boundaries
- consistency across contexts is eventual and event-driven

## 4. Entities and value objects

Entities (slice-relevant):
- `Tenant`
- `ClientProfile`
- `ScheduleSlot`
- `Booking`
- `AttendanceRecord`
- `Membership`
- `NotificationRequest`

Value objects (slice-relevant):
- `TenantId`
- `ClientId`
- `SlotId`
- `BookingId`
- `AttendanceId`
- `MembershipId`
- `NotificationId`
- `DateRange` (membership validity, cancellation window)
- `AttendanceStatus` (`Present`, `NoShow`)
- `BookingStatus` (`Requested`, `Confirmed`, `Cancelled`, `Completed`, `Waitlisted`)
- `NotificationChannel`
- `IdempotencyKey`

## 5. Invariants (must-hold rules)

From canonical invariants:
- `INV-TEN-001`: tenant identity uniqueness
- `INV-TEN-002`: suspended tenant cannot execute tenant-owned flows
- `INV-BKG-001`: confirmed bookings must not exceed capacity
- `INV-BKG-003`: one active booking per client-slot by policy
- `INV-BKG-004`: cancellation window enforcement
- `INV-ATT-001`: attendance idempotency
- `INV-MEM-001`: expired membership cannot be consumed
- `INV-MEM-002`: frozen membership cannot be consumed
- `INV-MEM-003`: consumed visits cannot exceed entitlement
- `INV-NTF-001`: duplicate notification request prevention
- `INV-X-001`: strict tenant isolation
- `INV-X-003`: tenant-owned events include `TenantId`
- `INV-X-004`: critical transitions must be auditable

## 6. Domain events

Platform:
- `TenantCreated`
- `TenantActivated`

Slice chain events:
- `ClientCreated`
- `BookingCreated`
- `BookingConfirmed`
- `BookingCancelled`
- `AttendanceMarked`
- `VisitConsumed`
- `NoShowRecorded`
- `NotificationRequested`
- `NotificationSent`
- `NotificationFailed`

Event metadata requirements:
- `TenantId` required for all tenant-owned events
- correlation/causation id required for end-to-end trace
- no localized user text in event payloads

## 7. Commands

Command set for first implementation:
- `CreateClient`
- `CreateScheduleSlot`
- `RequestBooking`
- `ConfirmBooking`
- `CancelBooking`
- `MarkAttendance`
- `RecordNoShow`
- `ConsumeVisit`
- `RequestNotification`

Command design rules:
- tenant scope is mandatory input or derived from scoped tenant context
- commands return typed `Result` / `Result<T>`
- handlers enforce invariant checks before state transition
- domain events published only from valid transitions

## 8. Queries

Read model/query set for first implementation:
- `GetTenantSchedule`
- `GetSlotAvailability`
- `GetClientBookings`
- `GetAttendanceByClass`
- `GetActiveMembershipForClient`
- `GetNotificationsByRecipient`

Query rules:
- all tenant-owned queries default to tenant filter
- privileged cross-tenant reads are explicit platform-only paths
- query models may compose across contexts but do not bypass ownership boundaries

## 9. Typed errors

Canonical error codes for this slice:
- `tenant.suspended`
- `tenant.isolation_violation`
- `crm.client_not_found`
- `schedule.slot_not_found`
- `schedule.class_cancelled`
- `booking.class_is_full`
- `booking.duplicate_active_booking`
- `booking.cancellation_window_expired`
- `attendance.already_marked`
- `attendance.invalid_state_transition`
- `membership.expired`
- `membership.frozen`
- `membership.visits_exhausted`
- `notification.channel_not_configured`
- `notification.duplicate_request`

Localization rule:
- domain/app layers return stable error codes only
- user-facing text is mapped at API/UI boundary with `uk-UA` support by default

## 10. Tenant isolation rules

Mandatory rules for first slice:
- every tenant-owned aggregate/entity carries `TenantId`
- command handlers must verify tenant ownership on load/mutate
- query handlers must apply tenant scope by default
- tenant-owned events must include `TenantId`
- background jobs/event consumers must restore tenant context before processing
- cross-tenant access attempts must fail with typed authorization/isolation error

Testing expectation for tenant safety:
- include positive and negative tenant-isolation scenarios for booking, attendance, membership usage, and notification request chains

## 11. Audit and logging considerations

Audit-required transitions:
- booking created/confirmed/cancelled
- attendance marked/no-show
- membership visit consumed
- notification requested/sent/failed

Audit envelope fields:
- `TenantId`
- aggregate id
- actor id/role
- action name
- timestamp (UTC)
- correlation id / trace id
- before/after state snapshot reference (or revision)

Logging policy:
- structured logs only
- include tenant and correlation context
- never log secrets or sensitive tokens

## 12. Persistence, API, UI, integration implications (downstream only)

Persistence implications:
- module-owned persistence per context
- tenant-scoped storage/query rules from persistence strategy
- optimistic concurrency on booking/attendance/membership transitions

API implications:
- action-oriented endpoints (`/bookings`, `/bookings/{id}/cancel`, `/attendance/mark`) not table CRUD

UI implications:
- workflow-driven screens (schedule -> booking -> attendance outcomes), no business rules in UI components

Integration implications:
- notifications and future automation consume events via reliable eventing/outbox/inbox strategy (#31, #100)

## 13. Acceptance criteria for this blueprint

- [x] vertical slice is explicitly chosen and justified
- [x] bounded contexts and ownership boundaries are documented
- [x] aggregate root and boundaries are defined
- [x] entities/value objects and invariants are documented
- [x] commands/queries/event model are documented
- [x] typed errors and localization boundary are documented
- [x] tenant isolation and audit requirements are documented
- [x] downstream persistence/API/UI considerations are listed only after domain design
- [x] issue unblock mapping and implementation sequencing are documented

## 14. Issues unblocked by this blueprint

Directly unblocked:
- #73 Tenant context propagation baseline
- #31 Canonical eventing architecture baseline (domain event boundaries clarified)
- #100 Outbox/inbox reliability strategy (event chain and metadata expectations clarified)
- #79 Testing architecture baseline (first-slice invariant/event test targets clarified)

M1 slice implementation alignment:
- #23 Scheduling aggregate and class availability flow
- #24 Booking lifecycle with capacity and cancellation rules
- #25 Attendance marking with idempotency checks
- #26 Notification request/sent/failure pipeline baseline
- #68 First vertical slice domain design and implementation alignment
- #70, #71, #74, #75, #84, #85, #86, #87, #89 (planning snapshot dependencies)

## 15. Implementation sequencing recommendations

Recommended sequence:
1. Finalize this blueprint and link it from #99.
2. Implement #73 tenant context propagation baseline using slice tenant rules.
3. Implement #31 eventing baseline aligned to this event catalog split (domain vs integration facts).
4. Implement #100 reliability strategy (outbox/inbox/idempotency) for this slice chain.
5. Deliver #23/#24 booking+scheduling foundation with invariant tests.
6. Deliver #25 attendance and membership usage coupling with idempotency.
7. Deliver #26 notification request pipeline from booking/attendance events.
8. Add tenant isolation and event-flow integration tests (#84, #89) before broadening scope.

Execution guardrails:
- keep changes vertical and bounded
- avoid cross-module direct data writes
- keep platform billing separate from studio client payment flows
- do not introduce schema-first/API-first shortcuts
