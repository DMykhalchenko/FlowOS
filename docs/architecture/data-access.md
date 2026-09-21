# Data Access

Trace ID: TRC-DATA-ACCESS-001

## EF Core Usage

- EF Core is the default ORM.
- Use feature/module-oriented persistence boundaries.

## Migrations

- Use migrations for schema evolution.
- Review migration impact for tenant safety and rollback readiness.

## Query Filters

- Tenant-aware query filtering by default for tenant-owned entities. **Not built:** there are no EF global query
  filters; isolation is an explicit `TenantId` predicate per query (ADR-0022, measured 2026-09-21).
- Explicit bypass allowed only in controlled platform/admin paths.

## Tenant Filters

- All critical queries must include tenant scope.
- Isolation tests are mandatory for critical flows.

## Transactions

- Keep transaction scope narrow and use-case focused.
- Avoid cross-module transactional coupling where events/outbox is more appropriate.

## Concurrency Handling

- Use optimistic concurrency for business-critical aggregates.
- Detect and resolve write conflicts explicitly.

## Optimistic Locking

- Prefer version/concurrency token approach for mutable aggregates.

## PostgreSQL Guidance

- Use relational model for transactional consistency.
- Use indexes with `TenantId` where needed.

## JSONB Guidance

- Use JSONB for bounded flexible metadata, not as substitute for core relational domain model.

## Full Text Search Guidance

- Prefer PostgreSQL full text search for initial search needs.
- Avoid external search engines unless justified later.

## Repository Guidance

- Repositories only where they add clear boundary/value.
- Do not create repository-per-entity by default.

## Anti-Pattern

- Avoid anemic CRUD design that bypasses domain behavior.
