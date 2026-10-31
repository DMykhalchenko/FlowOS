# Attendance Module

The live participation model is `ActOccurrence` (Domain) — one occurrence per class, its parts, the seal, the trust edges it makes eligible — documented as INV-ACT-* in `docs/domain/invariants.md`.

`AttendanceRecord` is a **frozen, read-only legacy archive** (DEC-145): the last production writer is gone, nothing marks a record any more, and it is kept, not deleted. It was the first-slice baseline of issue #25:

- `FlowOS.Modules.Attendance.Domain`
  - tenant-scoped `AttendanceRecord` aggregate baseline
  - idempotent repeated mark behavior (`MarkPresent`, `MarkNoShow`)
  - transition guard for invalid final-state changes
  - event: `AttendanceMarked`

Tests:

- `tests/Unit/FlowOS.Tests.Unit.Attendance.Domain`
- `tests/Integration/FlowOS.Tests.Integration.Attendance.Domain`
