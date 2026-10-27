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
- The token is PostgreSQL's own `xmin`: `Property<uint>("Version").HasColumnName("xmin").IsRowVersion()`, with an empty migration (a system column is not created). The repository's `SaveChangesAsync` turns `DbUpdateConcurrencyException` into the aggregate's own conflict code and clears the change tracker; the command runs through `OptimisticConflict.RunAsync` (BuildingBlocks.Application) so the loser re-reads and the domain answers against the winner's state.

## One Mechanism per Kind of Invariant

ADR-0029 / DEC-383. The mechanism follows the kind of invariant, not the module that found the race:

| Invariant | Mechanism |
|---|---|
| Rows of one table must not collide (equal key, overlapping interval) | a unique index or `EXCLUDE USING gist` constraint, translated to the domain error **by constraint name** in the repository |
| A decision over several rows or tables (a count against a capacity, a window shared by two modules) | a transaction-scoped advisory lock on a named resource, taken before the read (`HallWindowLock`) |
| One aggregate's own state transition | the `xmin` row version above |
| Claiming queue rows | `FOR UPDATE SKIP LOCKED` (the outbox drain) |

`SELECT … FOR NO KEY UPDATE` is not a general mechanism here: it holds a row lock across the handler, EF has no API for it, and the loser still needs a path. `AggregateConcurrencyGuardTests` reads the EF models offline and keeps `AggregateConcurrencyBaseline.txt` — the aggregate roots with no concurrency token — from growing; an aggregate held by a constraint or a lock instead of a token names it there.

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
