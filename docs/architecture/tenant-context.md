# Tenant Context Foundation (M0 #20)

Trace ID: TRC-TENANT-CONTEXT-001


## Purpose

Define the minimal tenant context abstraction used by application handlers and infrastructure adapters before auth (`#21`) and EF query policy hardening.

## Layer Placement

- `FlowOS.BuildingBlocks.Domain`
  - `TenantId`
  - `ITenantOwned`
- `FlowOS.BuildingBlocks.Application`
  - `TenantScope` (`None`, `Tenant`, `Global`)
  - `ITenantContext`, `ITenantContextAccessor`
  - `TenantScopeGuard`
  - `TenantContextMissingException` (`tenant.context_required`)
  - `TenantScopeViolationException` (`tenant.isolation_violation`)
- `FlowOS.BuildingBlocks.Infrastructure`
  - `ScopedTenantContextAccessor` (scoped runtime carrier, no auth coupling)

## Usage Contract

- Tenant-owned commands/queries must call `TenantScopeGuard.RequireTenant(...)`.
- Access to tenant-owned objects must use `TenantScopeGuard.EnsureTenantAccess(...)`.
- Platform/global operations must be explicit via `TenantScope.Global` and `TenantScopeGuard.RequireGlobal(...)`.
- Missing scope (`TenantScope.None`) is distinct from explicit global scope.

## Non-Goals in M0 #20

- No OpenIddict/identity claim resolution (covered by `#21`).
- No EF Core global query filters or migrations in this task.
- No module business workflows from M1.

## Build-on for Next Issues

- `#21`: map authenticated principal to tenant scope and set `ITenantContextAccessor` in request pipeline.
- `#22`: add CI gate coverage for tenant-isolation tests and regression checks.
- `#73`: define first-slice tenant context propagation baseline for commands, queries, events, and cross-context processing.

## Tenant Context Propagation Baseline (M1 #73)

This section defines the canonical propagation rules for the first vertical slice:

```text
Tenant -> Client -> Schedule Slot -> Booking -> Attendance -> Membership Usage -> Notification Request
```

Source blueprint:
- `docs/architecture/domain/first-vertical-slice-blueprint.md`

### Scope and intent

- Ensure all tenant-owned commands, queries, events, and background/event handlers run with explicit tenant context.
- Prevent accidental cross-tenant reads/writes through shared abstractions and handler guards.
- Keep tenant propagation consistent across synchronous and asynchronous boundaries.

### Propagation rules by operation type

#### Commands (state change)

- Tenant-owned command handlers MUST call `TenantScopeGuard.RequireTenant(...)` before loading or mutating state.
- Tenant-owned aggregate loads MUST include tenant scope and ownership verification.
- Global/platform commands MUST be explicit and MUST use `TenantScopeGuard.RequireGlobal(...)`.
- Commands that fan out follow-up operations MUST pass `TenantId` explicitly to those operations.

#### Queries (read operations)

- Tenant-owned queries MUST apply tenant filter as default behavior.
- Query handlers MUST reject missing tenant context for tenant-owned reads.
- Cross-tenant query paths are forbidden in normal tenant role flows.
- Explicit cross-tenant reads require global scope and audited authorization path.

#### Domain and integration events

- Tenant-owned events MUST include `TenantId` (`INV-X-003`).
- Event consumers MUST restore tenant context before business logic execution.
- Consumers MUST reject events missing required tenant metadata for tenant-owned contracts.
- Correlation and causation metadata SHOULD be preserved to maintain tenant-safe tracing.

### Cross-tenant access prevention model

Default deny model:
- no tenant-owned operation executes with `TenantScope.None`
- no tenant-owned operation may access data from a different `TenantId`

Enforcement layers:
- Application layer: `TenantScopeGuard` precondition checks
- Domain ownership checks: `EnsureTenantAccess(...)` for tenant-owned entities
- Event contracts: required `TenantId` payload
- Infrastructure adapters: tenant-scoped data access and context restoration

Failure behavior:
- missing tenant context -> `tenant.context_required`
- cross-tenant access attempt -> `tenant.isolation_violation`
- suspended tenant transactional flow -> `tenant.suspended`

### Tenant-scoped contract baseline (first slice)

Required tenant metadata in first-slice contracts:
- `CreateClient`, `CreateScheduleSlot`, `RequestBooking`, `ConfirmBooking`, `CancelBooking`, `MarkAttendance`, `ConsumeVisit`, `RequestNotification`
- `GetTenantSchedule`, `GetSlotAvailability`, `GetClientBookings`, `GetAttendanceByClass`, `GetActiveMembershipForClient`, `GetNotificationsByRecipient`
- `BookingCreated`, `BookingConfirmed`, `BookingCancelled`, `AttendanceMarked`, `VisitConsumed`, `NoShowRecorded`, `NotificationRequested`, `NotificationSent`, `NotificationFailed`

Contract rule:
- tenant-owned command/query/event contracts are incomplete if `TenantId` is absent or not validated at handler boundary

### First-slice propagation mapping

| Slice step | Owning context | Tenant context requirement | Enforcement note |
| --- | --- | --- | --- |
| Client creation | CRM | Tenant scope required | `RequireTenant` + client ownership checks |
| Slot publication/query | Scheduling | Tenant scope required | tenant-scoped slot visibility |
| Booking request/confirm/cancel | Booking | Tenant scope required | capacity + ownership + cancellation policy checks |
| Attendance mark/no-show | Attendance | Tenant scope required | idempotency + booking ownership correlation |
| Membership usage consume | Memberships | Tenant scope required | entitlement checks must use same `TenantId` |
| Notification request/send/fail | Notifications | Tenant scope required | event payload and delivery record carry `TenantId` |

### Testing strategy baseline for tenant propagation

Test categories required for #73:
- tenant isolation integration tests (positive + negative paths)
- cross-tenant access denial tests
- command/query tenant filtering tests
- event payload tenant propagation tests
- async consumer context restoration tests (when handlers exist)

Minimum invariant linkage:
- `INV-TEN-001`, `INV-TEN-002`, `INV-TEN-003`
- `INV-X-001`, `INV-X-003`

### First-slice references

This tenant baseline is normative for first-slice implementation issues:
- #23 Scheduling aggregate and class availability flow
- #24 Booking lifecycle with capacity and cancellation rules
- #25 Attendance marking with idempotency checks
- #26 Notification request/sent/failure pipeline baseline
- #71 Membership usage baseline for attendance consumption

## Tenant Isolation Enforcement Checklist (M0 #98)

Use this checklist as a required validation gate for tenant-scoped work.

- [ ] Tenant-owned entities require `TenantId` (`ITenantOwned` contract for shared abstractions).
- [ ] Tenant-owned commands/queries require explicit tenant scope via `TenantScopeGuard.RequireTenant(...)`.
- [ ] Tenant-owned events/contracts include `TenantId` (see `docs/domain/events.md` and `docs/architecture/eventing.md`).
- [ ] Tenant-owned background jobs restore explicit tenant context before handler logic.
- [ ] Persistence adapters do not bypass tenant scope rules from `docs/architecture/persistence-strategy.md`.
- [ ] Tests prove tenant isolation for critical flows (no cross-tenant access, tenant scope validation, context propagation).

## M0 #98 Enforcement Evidence Mapping

This section defines where each checklist item is currently enforced or explicitly deferred.

| Checklist item | Current enforcement |
| --- | --- |
| Tenant-owned entities require `TenantId` | `ITenantOwned` contract and architecture tests under `tests/Architecture/*` |
| Tenant-owned commands/queries are scoped | `TenantScopeGuard` + architecture tests (`RequireTenant`, `EnsureTenantAccess`) |
| Tenant-owned events include `TenantId` | Architecture contract requirement documented in `docs/domain/events.md` and `docs/architecture/eventing.md`; implementation-event test deferred until concrete event contracts are added |
| Tenant-owned jobs restore tenant context | Guard and context accessor behavior covered in tenancy architecture tests; job-level tests deferred until first tenant-owned job handlers exist |
| Persistence adapters do not bypass scope | Policy defined in `docs/architecture/persistence-strategy.md`; persistence adapter tests deferred until tenant-aware repositories/query filters are implemented |
| Tests prove critical isolation | `tests/Architecture/FlowOS.Tests.Architecture/Tenancy/*` executed by `dotnet test`, `./dev.ps1 test`, and `./dev.ps1 ci` |

## Validation Surface (Current M0 Baseline)

- Automated tests:
  - `tests/Architecture/FlowOS.Tests.Architecture/Tenancy/TenantScopeGuardTests.cs`
  - `tests/Architecture/FlowOS.Tests.Architecture/Tenancy/TenantIsolationEnforcementTests.cs`
- Documentation contracts:
  - `docs/domain/events.md` (tenant-owned event `TenantId` requirements)
  - `docs/architecture/persistence-strategy.md` (tenant-scoped persistence rules)
- Quality gate visibility:
  - `docs/process/quality-gates.md`
  - `dev.ps1` (`test` and `ci` stages execute architecture tenancy tests through solution test run)
