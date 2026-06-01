# Booking Module

Initial first-slice baseline added for issue #24:

- `FlowOS.Modules.Booking.Domain`
  - tenant-scoped `Booking` aggregate baseline
  - lifecycle states: `Requested`, `Confirmed`, `Cancelled`
  - policy guards: suspended tenant, capacity, duplicate active booking, cancellation window
  - first-slice events: `BookingCreated`, `BookingConfirmed`, `BookingCancelled`

Tests:

- `tests/Unit/FlowOS.Tests.Unit.Booking.Domain`
  - booking invariant and lifecycle transition tests
- `tests/Integration/FlowOS.Tests.Integration.Booking.Domain`
  - tenant-isolated create/cancel path checks using tenant scope guard
