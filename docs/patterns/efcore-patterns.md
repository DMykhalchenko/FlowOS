# EF Core Patterns

Trace ID: TRC-PATTERN-EFCORE-001

## Purpose

Document EF Core conventions for PostgreSQL and tenant-aware persistence.

## Core Rules

- use EF Core migrations for schema evolution
- keep module persistence isolated by module boundaries
- include `TenantId` in tenant-owned tables
- avoid lazy-loading hidden behavior in core domain flows

## Configuration Pattern

- use `IEntityTypeConfiguration<T>` per aggregate
- configure required fields and indexes explicitly
- define composite unique keys for tenant-scoped natural keys

## Query Pattern

- apply `AsNoTracking()` for read-only queries where useful
- keep query predicates explicit and tenant-safe
- avoid loading large object graphs by default

## Transaction Pattern

- keep transaction scope small and use-case focused
- do not include unrelated module work in one transaction
- use outbox/event publication pattern for cross-module consistency

## Migration Pattern

- generate migrations in predictable module-aware structure
- review SQL for tenant indexes and foreign keys
- never apply destructive migration changes without explicit approval
