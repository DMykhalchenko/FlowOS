# Solution Structure

## Recommended Layout

```text
FlowOS.sln
src/
  FlowOS.AppHost/
  FlowOS.ServiceDefaults/
  FlowOS.Web/
  FlowOS.Infrastructure/
  FlowOS.BuildingBlocks/
  Modules/
    CRM/
    Scheduling/
    Booking/
    Attendance/
    Memberships/
    Payments/
    Notifications/
    Gamification/
    Commerce/
    Integrations/
    Analytics/
tests/
docs/
deploy/
tools/
```

## Project Naming Conventions

- `FlowOS.<Area>` for top-level projects.
- `FlowOS.Modules.<Module>.<Layer>` for module projects.
- `FlowOS.Tests.<Scope>` for test projects.

## Boundaries

- `BuildingBlocks`: shared primitives (tenant, result/error, ids, events contracts).
- `Modules/*`: domain/application/infrastructure/contracts/web by module.
- `FlowOS.Web`: composition root + web host + UI routing.
- `FlowOS.Infrastructure`: cross-module technical infrastructure.
- `FlowOS.AppHost` and `FlowOS.ServiceDefaults`: Aspire orchestration defaults.

## Allowed Dependencies

- Module Domain -> BuildingBlocks only.
- Module Application -> Module Domain + BuildingBlocks.
- Module Infrastructure -> Module Application/Domain contracts + infrastructure libs.
- Web -> module contracts/application endpoints (not module internals).

## Forbidden Dependencies

- Module-to-module direct domain coupling.
- UI/Web project holding business rules.
- Domain referencing infrastructure packages.

## Tests Placement

- `tests/Unit/*` for domain/application fast tests.
- `tests/Integration/*` for DB/integration flows.
- `tests/Component/*` for Blazor component tests.
- `tests/Smoke/*` for E2E smoke scenarios.
