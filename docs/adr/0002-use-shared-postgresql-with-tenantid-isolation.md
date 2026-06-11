# ADR-0002: Use Shared PostgreSQL with TenantId Isolation

- Status: Accepted
- Date: 2026-05-29
- Trace ID: TRC-ADR-0002

## Context

FlowOS is multi-tenant by architecture and must enforce tenant safety from the first production baseline.
The system currently targets a shared infrastructure model with strict tenancy controls, while preserving a future path for enterprise isolation if needed.

## Decision

FlowOS uses one shared PostgreSQL database with logical isolation by `TenantId`.

Baseline rules:

- `TenantId` is required for all tenant-owned data.
- Tenant-scoped queries are the default for tenant-owned reads/writes.
- Tenant-owned events must include `TenantId`.
- Background jobs and event handlers must execute with explicit tenant context.
- Database-per-tenant is **not** adopted in the initial architecture.
- Any future enterprise isolation model (including database-per-tenant) requires an explicit ADR.

## Considered Options

- Shared PostgreSQL + `TenantId` logical isolation (selected)
- Database-per-tenant from day one (rejected)

## Consequences

Positive:

- Simpler operations and lower cost at current scale.
- Faster delivery with consistent tenancy model across modules.
- Clear path to enforce tenant-aware query/event/job patterns.

Trade-offs:

- Tenant isolation depends on strict application/query discipline.
- Requires strong testing and review gates for tenant leakage risks.

## Rollback / Revisit Criteria

Revisit when one or more apply:

- contractual or regulatory isolation requirements exceed logical isolation,
- enterprise customer requirements demand stronger physical isolation,
- or operational evidence shows shared model constraints that cannot be mitigated safely.

Any isolation model change requires a new ADR covering migration, data separation, security controls, and rollback.

## Related Documents

- `AGENTS.md`
- `docs/architecture/stack.md`
- `docs/architecture/tenant-strategy.md`
- `docs/architecture/security.md`
- `docs/architecture/domain-design-process.md`
