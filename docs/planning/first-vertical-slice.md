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

M1 slice implementation hierarchy (open tasks — implementation work):

| Slice | Feature (design) | Implementation tasks |
|---|---|---|
| Client baseline | `#74` Client lifecycle baseline → `#68` | `#408` aggregate, `#409` command handlers, `#410` read model |
| Scheduling baseline | `#23` Scheduling aggregate → `#17` / `#68` | `#411` aggregate, `#412` command handlers, `#413` read model |
| Booking baseline | `#24` Booking lifecycle → `#17` / `#68` | `#414` aggregate, `#415` command handlers |
| Attendance baseline | `#25` Attendance marking → `#17` / `#68` | `#416` aggregate, `#417` command handlers |
| Notifications baseline | `#26` Notification pipeline → `#18` / `#68` | `#418` aggregate + pipeline, `#419` event handlers + delivery |

Native GitHub sub-issue relations are used where available (all tasks above are linked as sub-issues to their parent features). Body-mirror `Parent relation:` links are included in each task as fallback evidence.

Relation tooling limitation: native sub-issue write via MCP is supported; native sub-issue reads via `get_sub_issues` confirmed working. No tooling gap blocks current hierarchy maintenance.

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

| Slice | Can start? | Reason |
|---|---|---|
| **Client baseline** | **Yes — start here** | No upstream domain dependency. `TenantId`/`ITenantOwned` from M0 is the only prerequisite. Tasks `#408`–`#410` are ready to pick up. |
| Scheduling baseline | Yes (parallel) | Also has no blocking domain dependency. Can proceed in parallel with Client. Tasks `#411`–`#413`. |
| Booking baseline | After scheduling | Requires `GetClassAvailabilityQuery` from Scheduling read model (`#413`). Tasks `#414`–`#415`. |
| Attendance baseline | After booking | Requires `BookingCreated`/`BookingConfirmed` events from Booking module. Tasks `#416`–`#417`. |
| Notifications baseline | After attendance | Requires `AttendanceMarked` and `BookingCreated` events. Tasks `#418`–`#419`. |

Frontend/API tasks for each slice must not move to Ready before backend contract (aggregate + command handlers) is complete.

See also:
- `docs/domain/commands-and-queries.md` (command/query contracts)
- `docs/process/project-management/collaboration-workflow.md` (status + ownership flow)
