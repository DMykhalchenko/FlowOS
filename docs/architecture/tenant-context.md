# Tenant Context Foundation (M0 #20)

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
