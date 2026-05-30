# GitHub Bootstrap Plan (M0-M1)

## Purpose

Provide a ready-to-execute GitHub planning bootstrap aligned with:

- `docs/process/project-management/github-project-management.md`
- `docs/process/project-management/label-taxonomy.md`
- `docs/process/project-management/issue-traceability-rules.md`
- `docs/process/project-management/milestones-roadmap.md`

## Current Bootstrap Status (2026-05-29)

- Milestones `M0`..`M4` are created with target due dates from this plan.
- Labels from baseline taxonomy for bootstrap work are present (`type:*`, `priority:*`, `domain:*`, `tenant`, `security`, `audit`, `size:*`).
- Project workflow and required fields are configured across FlowOS projects.
- Canonical bootstrap issue set is `#14`..`#26`.
- Duplicate bootstrap issue set `#1`..`#13` was removed after canonicalization of `#14`..`#26`.

## Current Planning Snapshot (2026-05-29)

Roadmap Project `#7` execution split:

- `Ready` (M0 execution wave):
  - Epics: `#14`, `#15`, `#16`
  - Features/Task: `#19`, `#20`, `#21`, `#22`
- `Backlog` (M1 after M0 gates):
  - Epics: `#17`, `#18`
  - Features: `#23`, `#24`, `#25`, `#26`

Rationale:
- M0 items are unblocked and satisfy DoR baseline for foundation work.
- M1 slice remains in backlog until M0 architecture and quality gates are in place.

### Canonical M0/M1 Issues

- Epics: `#14`, `#15`, `#16`, `#17`, `#18`
- Features/Tasks: `#19`, `#20`, `#21`, `#22`, `#23`, `#24`, `#25`, `#26`

## Milestones to Create

1. `M0 - Foundation & Pre-MVP Setup` (due: `2026-06-30`)
2. `M1 - Core Operations MVP` (due: `2026-08-31`)
3. `M2 - Payments & Memberships` (due: `2026-10-31`)
4. `M3 - Engagement, Shop, Analytics` (due: `2026-12-15`)
5. `M4 - SaaS Hardening` (due: `2027-02-28`)

## Labels to Ensure

Use `docs/process/project-management/label-taxonomy.md` as source of truth.

## M0 Epics

### [Epic] Platform Foundation
- Labels: `type:epic`, `domain:platform`, `priority:P0`, `tenant`
- Milestone: `M0 - Foundation & Pre-MVP Setup`
- Trace Scope: `TRC-001`
- Coverage Goal: tenant-aware base platform with enforced module boundaries.

### [Epic] Auth and Security Baseline
- Labels: `type:epic`, `domain:auth`, `priority:P0`, `security`, `audit`
- Milestone: `M0 - Foundation & Pre-MVP Setup`
- Trace Scope: `TRC-001`
- Coverage Goal: secure authentication and authorization baseline for tenant-scoped operations.

### [Epic] Delivery and Quality Baseline
- Labels: `type:epic`, `domain:platform`, `priority:P1`
- Milestone: `M0 - Foundation & Pre-MVP Setup`
- Trace Scope: `TRC-001`
- Coverage Goal: CI, tests, and governance checks for repeatable delivery.

## M1 Epics (First Vertical Slice)

### [Epic] Core Scheduling and Booking Slice
- Labels: `type:epic`, `domain:scheduling`, `domain:booking`, `priority:P0`, `tenant`
- Milestone: `M1 - Core Operations MVP`
- Trace Scope: `TRC-004, TRC-005, TRC-006`
- Coverage Goal: end-to-end schedule->booking->attendance flow with tenant isolation.

### [Epic] Notifications and Reminders Baseline
- Labels: `type:epic`, `domain:notifications`, `priority:P1`, `tenant`
- Milestone: `M1 - Core Operations MVP`
- Trace Scope: `TRC-009`
- Coverage Goal: event-driven notifications and retry-safe reminder baseline.

## Initial Feature/Task Backlog Seed

## M0

### [Feature] Solution skeleton and module boundaries
- Parent Epic: Platform Foundation
- Trace IDs: `TRC-001`
- Invariants Covered: `INV-TEN-001, INV-TEN-002, INV-X-001`
- Events Affected: `TenantCreated`
- Labels: `type:feature`, `domain:platform`, `priority:P0`, `size:M`

### [Task] Implement tenant context abstraction and scoped query policy
- Parent: Solution skeleton and module boundaries
- Trace IDs: `TRC-001`
- Command/Query Scope: `CreateTenant, GetTenantSettings`
- Architecture Reference: `docs/architecture/persistence-strategy.md`
- Acceptance Expectations:
  - tenant-owned entities include `TenantId`
  - tenant-owned queries are tenant-scoped by default
  - background jobs/events preserve explicit tenant context
  - tests cover tenant isolation
- Labels: `type:task`, `domain:platform`, `priority:P0`, `tenant`, `size:M`

### [Feature] OpenIddict baseline with local and social placeholders
- Parent Epic: Auth and Security Baseline
- Trace IDs: `TRC-001`
- Invariants Covered: `INV-TEN-003, INV-X-001`
- Events Affected: `TenantActivated`
- Labels: `type:feature`, `domain:auth`, `priority:P0`, `security`, `size:M`

### [Feature] CI baseline with tenant isolation test gate
- Parent Epic: Delivery and Quality Baseline
- Trace IDs: `TRC-001`
- Invariants Covered: `INV-X-001`
- Events Affected: `TenantCreated`
- Labels: `type:feature`, `domain:platform`, `priority:P1`, `size:S`

## M1

### [Feature] Scheduling aggregate and class availability flow
- Parent Epic: Core Scheduling and Booking Slice
- Trace IDs: `TRC-004`
- Invariants Covered: `INV-SCH-001, INV-SCH-002, INV-X-001`
- Events Affected: `ScheduleCreated, BookingOpened`
- Labels: `type:feature`, `domain:scheduling`, `priority:P0`, `tenant`, `size:L`

### [Feature] Booking lifecycle with capacity and cancellation rules
- Parent Epic: Core Scheduling and Booking Slice
- Trace IDs: `TRC-005`
- Invariants Covered: `INV-BKG-001, INV-BKG-002, INV-BKG-003, INV-X-001`
- Events Affected: `BookingCreated, BookingConfirmed, BookingCancelled`
- Labels: `type:feature`, `domain:booking`, `priority:P0`, `tenant`, `size:L`

### [Feature] Attendance marking with idempotency checks
- Parent Epic: Core Scheduling and Booking Slice
- Trace IDs: `TRC-006`
- Invariants Covered: `INV-ATT-001, INV-ATT-002, INV-X-001`
- Events Affected: `AttendanceMarked`
- Labels: `type:feature`, `domain:attendance`, `priority:P1`, `tenant`, `size:M`

### [Feature] Notification request/sent/failure pipeline baseline
- Parent Epic: Notifications and Reminders Baseline
- Trace IDs: `TRC-009`
- Invariants Covered: `INV-NTF-001, INV-NTF-002, INV-X-002`
- Events Affected: `NotificationRequested, NotificationSent, NotificationFailed`
- Labels: `type:feature`, `domain:notifications`, `priority:P1`, `tenant`, `size:M`

### M1 gap to add: [Feature] Client profile baseline for booking operations
- Parent Epic: Core Scheduling and Booking Slice
- Trace IDs: `TRC-003`
- Invariants Covered: `INV-CRM-002, INV-X-001`
- Events Affected: `ClientCreated`
- Labels: `type:feature`, `domain:crm`, `domain:booking`, `priority:P1`, `tenant`, `size:M`
- Milestone: `M1 - Core Operations MVP`
- Scope:
  - minimal tenant-scoped Client identity/profile needed for booking ownership
  - full lead lifecycle remains out of scope unless separately planned
- Reason:
  - M1 roadmap includes CRM basics
  - first vertical slice includes Client
  - booking requires a stable tenant-scoped client reference

## Project Board Setup

Create one GitHub Project with status values:

- Backlog
- Ready
- In Progress
- In Review
- Blocked
- Done

Project fields:

- Priority: `P0`, `P1`, `P2`, `P3`
- Size: `XS`, `S`, `M`, `L`, `XL`
- Domain: from label taxonomy
- Target Milestone
- Risk: `Low`, `Medium`, `High`

## Execution Order

1. Create milestones with exact due dates.
2. Ensure labels exist.
3. Create epics for M0, then M1.
4. Create features/tasks and link to parent epics.
5. Assign milestone, labels, and initial Project status `Backlog`.

## Recommended GitHub Relations Setup

Use GitHub first-class sub-issue and dependency relationships as the canonical hierarchy source.

### Parent/Child hierarchy

- `#14` parent of `#19`
- `#19` parent of `#20` (or document justified exception if `#20` remains directly under `#14`)
- `#15` parent of `#21`
- `#16` parent of `#22`
- `#17` parent of `#23`, `#24`, `#25`, and future Client profile baseline issue
- `#18` parent of `#26`
- `#37` parent of `#38`, `#39`, `#40`, `#41`, `#42`, `#43`
- `#38` parent of `#44`
- `#39` parent of `#45`
- `#40` parent of `#46`
- `#41` parent of `#47`
- `#42` parent of `#48`
- `#43` parent of `#49`

### Dependencies (`blocked by` / `blocking`)

- `#20` blocked by `#19` only if `#19` is not complete
- `#23` blocked by `#20`
- `#24` blocked by `#23`
- `#25` blocked by `#24`
- `#26` blocked by `#23`, `#24`, `#25` as event sources mature
- `#21` blocked by `#20` if tenant context is required for auth baseline
- `#22` should block M1 work until CI quality gates are active

### Governance note

- Body links may remain as human-readable mirrors, but GitHub Relations/Sub-issues and dependency relationships are authoritative.
