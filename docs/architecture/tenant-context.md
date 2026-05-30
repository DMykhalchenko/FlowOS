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
