# Attendance Module

Initial first-slice baseline added for issue #25:

- `FlowOS.Modules.Attendance.Domain`
  - tenant-scoped `AttendanceRecord` aggregate baseline
  - idempotent repeated mark behavior (`MarkPresent`, `MarkNoShow`)
  - transition guard for invalid final-state changes
  - event: `AttendanceMarked`

Tests:

- `tests/Unit/FlowOS.Tests.Unit.Attendance.Domain`
- `tests/Integration/FlowOS.Tests.Integration.Attendance.Domain`
