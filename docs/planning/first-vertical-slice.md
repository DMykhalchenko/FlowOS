# First Vertical Slice

## Slice

Tenant -> Client -> Class / Schedule -> Booking -> Attendance -> Notification

## Purpose

Validate core architecture with a real end-to-end domain flow before broad feature expansion.

## Canonical GitHub Scope (M1)

- Epic: `#17` Core Scheduling and Booking Slice
- Epic: `#18` Notifications and Reminders Baseline
- Features: `#23`, `#24`, `#25`, `#26`
- Milestone: `M1 - Core Operations MVP`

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

See also:
- `docs/domain/commands-and-queries.md` (command/query contracts)
- `docs/process/project-management/collaboration-workflow.md` (status + ownership flow)
