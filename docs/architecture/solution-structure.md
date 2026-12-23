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
    Compliance/
    ContentHub/
    Conversations/
    CRM/
    Gamification/
    Integrations/
    Leasing/
    LearningPaths/
    Memberships/
    Messenger/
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

## Allowed Dependencies

- Module Domain -> BuildingBlocks only.
- Module Application -> Module Domain + BuildingBlocks.
- Module Infrastructure -> Module Application/Domain contracts + infrastructure libs.
- Web -> module contracts/application endpoints (not module internals).
  - **Recorded exception (#8602):** a Web class may name a module's `DbContext` when it is a backfill, seeder or purge that runs outside a request, a recipient resolver or per-operation client that resolves it from a child scope, or a feed source. The files that do are the allowlist in `WebModuleDbContextAllowlistGuardTests` (`tests/Architecture/`): a new file fails the build until its read is behind a module contract, and an entry whose file stops naming the type fails too, so the list only shrinks. Registration and health checks in the composition root are not counted.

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
