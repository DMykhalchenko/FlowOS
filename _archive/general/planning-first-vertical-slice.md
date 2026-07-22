<!-- STATUS: ARCHIVED — early M1 planning snapshot. Superseded by docs/domain/first-vertical-slice.md and docs/architecture/domain/first-vertical-slice-blueprint.md. -->

# First Vertical Slice

## Slice

Tenant -> Client -> Class / Schedule -> Booking -> Attendance -> Notification

## Purpose

Validate core architecture with a real end-to-end domain flow before broad feature expansion.

## Canonical GitHub Scope (M1)

Planning epics and features (closed — design complete):
- Epic `#68` First vertical slice domain design and implementation alignment
  - Epic `#17` Core Scheduling and Booking Slice
  - Epic `#18` Notifications and Reminders Baseline

M1 slice implementation state (as of 2026-06-04):

Domain aggregates, command/query handlers, and REST API endpoints are fully implemented for all 5 slices. Open tasks cover application layer gaps and Blazor UI.

**Application layer gaps (open):**

| Task | Scope | Parent |
|---|---|---|
| `#421` UpdateClientProfile command + handler + endpoint | CRM | `#74` |
| `#422` SearchClients query + handler + endpoint | CRM | `#74` |
| `#423` GetClassAvailability query + handler + endpoint | Scheduling | `#23` |

**Blazor UI tasks (open — blocked by #424):**

| Task | Pages | Parent |
|---|---|---|
| `#424` Blazor Web App bootstrap — layout, auth, wrapper components | `FlowOS.Web` shell | `#68` |
| `#425` CRM admin pages | `/admin/crm/*` | `#74` |
| `#426` Schedule admin pages | `/admin/schedule` | `#23` |
| `#427` Booking admin pages | `/admin/bookings` | `#24` |
| `#428` Attendance admin page | `/admin/attendance` | `#25` |
| `#429` Notifications admin page | `/admin/notifications` | `#26` |
| `#430` Memberships admin pages | `/admin/memberships` | `#26` |
| `#431` Payments admin pages | `/admin/payments` | `#26` |
| `#432` Shop admin pages | `/admin/shop` | `#26` |
| `#433` Gamification admin page | `/admin/gamification` | `#26` |

Native GitHub sub-issue relations are used where available (all tasks above are linked as sub-issues to their parent features). Body-mirror `Parent relation:` links are included in each task as fallback evidence.

Milestone: `M1 - Core Operations MVP`

## Bounded contexts involved

- Platform / Tenancy
- CRM (Client baseline)
- Scheduling
- Booking
- Attendance
- Notifications

## Aggregate roots

- Tenant
- Client
- ClassSchedule
- Booking
- AttendanceRecord (or attendance aggregate equivalent)
- NotificationRequest (application/integration boundary aggregate where applicable)

## Entities

- TenantUser (identity mapping)
- ClientProfile
- ClassSession
- BookingEntry
- AttendanceEntry

## Commands

- CreateTenantCommand
- CreateClientCommand
- CreateClassScheduleCommand
- CreateBookingCommand
- CancelBookingCommand
- MarkAttendanceCommand
- RequestNotificationCommand

## Queries

- GetTenantScheduleQuery
- GetClientBookingsQuery
- GetClassAvailabilityQuery
- GetAttendanceByClassQuery
- GetPendingNotificationsQuery

## Domain events

- TenantCreated
- ClientCreated
- ClassScheduled
- BookingCreated
- BookingCancelled
- AttendanceMarked
- NotificationRequested
- NotificationSent

## Expected business errors

- TenantNotActive
- ClientNotFound
- ClassNotFound
- ClassIsFull
- BookingAlreadyExists
- BookingCancellationWindowExpired
- AttendanceAlreadyMarked
- NotificationChannelNotConfigured

## Localization requirements

- All user-facing errors must be localizable.
- Default user-facing language support must include `uk-UA`.
- Domain returns typed errors/codes; UI/API maps to localized text.

## Tenant isolation rules

- all tenant-owned entities include `TenantId`
- all read/write operations are tenant-scoped by default
- events for tenant-owned data include `TenantId`
- no cross-tenant query path without explicit privileged flow

## API/UI flows

### API flow
1. Tenant-scoped user requests schedule.
2. User creates booking for class session.
3. Instructor/reception marks attendance.
4. Notification event pipeline triggers reminders/follow-ups.

### UI flow (Blazor)
1. Client opens Schedule page.
2. Client books class from schedule action.
3. Admin/Instructor marks attendance in attendance page.
4. Client sees booking/attendance/notification state updates.

## Test scenarios

- tenant isolation positive/negative tests
- booking capacity invariant tests
- duplicate booking prevention tests
- cancellation window rule tests
- attendance idempotency tests
- notification trigger-on-event tests
- localized error mapping tests (`uk-UA`)
- integration test for end-to-end slice persistence + event flow

## Out of scope for first slice

- full memberships lifecycle
- payment checkout flows
- commerce/gamification full logic
- native mobile implementation

## Completion signal

Slice is complete when all architectural validation goals are proven with tests and usable UI/API flow.

Process gates:
- issue traceability fields are complete (`Trace IDs`, invariants/events, tests)
- tenant isolation checks are green for critical flows
- impacted documentation is updated in the same PR

## M1 Slice Readiness (as of 2026-06-04)

| Slice | Backend | UI |
|---|---|---|
| Client baseline | Done. Gap: `#421` UpdateClientProfile, `#422` SearchClients | `#425` — blocked by `#424` and `#421`/`#422` |
| Scheduling baseline | Done. Gap: `#423` GetClassAvailability | `#426` — blocked by `#424` and `#423` |
| Booking baseline | Done | `#427` — blocked by `#424` and `#423` |
| Attendance baseline | Done | `#428` — blocked by `#424` |
| Notifications baseline | Done | `#429` — blocked by `#424` |

Start order: `#421`, `#422`, `#423` (parallel) → `#424` → `#425`–`#429` (parallel once shell is done).

Blazor UI pages must not start before `#424` (app shell) is complete. Per `docs/architecture/ux-backend-readiness-checklist.md`: frontend is gated on backend-ready checklist — all required commands and queries must exist before page implementation begins.

See also:
- `docs/domain/commands-and-queries.md` (command/query contracts)
- `docs/process/project-management/collaboration-workflow.md` (status + ownership flow)
