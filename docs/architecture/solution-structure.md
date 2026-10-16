# Solution Structure

Trace ID: TRC-SOLUTION-STRUCTURE-001


## Recommended Layout

```text
FlowOS.sln
src/
  BuildingBlocks/
    FlowOS.BuildingBlocks.Domain/
    FlowOS.BuildingBlocks.Application/
    FlowOS.BuildingBlocks.Infrastructure/
  Modules/
    Platform/
      FlowOS.Modules.Platform.Domain/
      FlowOS.Modules.Platform.Application/
      FlowOS.Modules.Platform.Infrastructure/
    Attendance/
    Booking/
    ContentHub/
    Conversations/
    CRM/
    Gamification/
    Integrations/
    LearningPaths/
    Memberships/
    Notifications/
    Payments/
    Practitioner/
    Relationships/
    Scheduling/
    Shop/
    Telegram/
  Web/
    FlowOS.Web/
tests/
  Architecture/
docs/
```

## Project Naming Conventions

- `FlowOS.<Area>` for top-level projects.
- `FlowOS.Modules.<Module>.<Layer>` for module projects.
- `FlowOS.Tests.<Scope>` for test projects.

## Boundaries

- `BuildingBlocks`: shared primitives only (tenant abstractions, result/error, ids, contracts).
- `Modules/*`: module-owned domain/application/infrastructure, with internal ownership per module.
- `FlowOS.Web`: composition root + web host. No business rules in controllers/pages/components.
- Non-Platform modules may remain placeholder folders in M0 until their owning slices are scheduled.

## Allowed Dependencies

- Module Domain -> BuildingBlocks only.
- Module Application -> Module Domain + BuildingBlocks.
- Module Infrastructure -> Module Application/Domain contracts + infrastructure libs.
- Web -> module contracts/application endpoints (not module internals).

## Forbidden Dependencies

- Module-to-module direct domain coupling.
- UI/Web project holding business rules.
- Domain referencing infrastructure packages.
- No direct writes to foreign module tables.
- No shared mutable entities across module boundaries.

## Tenant-Aware Foundation

- Tenant-owned data must remain tenant-scoped by design (`TenantId`) in downstream module implementations.
- Persistence implementation must follow `docs/architecture/persistence-strategy.md`.
- Tenant resolution/middleware/global filters are intentionally out of M0 issue #19 scope and are handled in later issues.
- Tenant context abstractions and scoped guards are defined in `docs/architecture/tenant-context.md` (M0 issue #20).

## Tests Placement

- `tests/Unit/*` for domain/application fast tests.
- `tests/Integration/*` for DB/integration flows.
- `tests/Component/*` for Blazor component tests.
- `tests/Smoke/*` for E2E smoke scenarios.
