# Scheduling Module

Initial first-slice baseline added for issue #23:

- `FlowOS.Modules.Scheduling.Domain`
  - tenant-scoped `ScheduleSlot` aggregate baseline
  - slot lifecycle states: `Draft`, `BookingOpen`, `Cancelled`
  - first-slice events: `ScheduleCreated`, `BookingOpened`, `ClassCancelled`

Tests:

- `tests/Unit/FlowOS.Tests.Unit.Scheduling.Domain`
  - invariant and transition tests for scheduling slot lifecycle
