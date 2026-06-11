# Data Model

Trace ID: TRC-DATA-MODEL-001


## Purpose

This document is the reference for the **concrete shape** of FlowOS persisted data: how
tables are organized per module, the standard columns every tenant-owned table carries,
and the conventions for keys, value objects, relationships, and enumerations.

It complements two adjacent documents and does not restate them:

| Concern | Document |
|---------|----------|
| Persistence policy and rationale (why) | `docs/architecture/persistence-strategy.md` |
| EF Core / PostgreSQL query and access rules (how to read/write) | `docs/architecture/data-access.md` |
| Concrete table shape and column conventions (this document) | `docs/architecture/data-model.md` |

The data model is a **consequence of domain design**, not a starting point. Model the
aggregate first; see `docs/architecture/domain-design-process.md`.

## Schema Organization

FlowOS uses **schema per module** with **DbContext per module**. The canonical schema list
(`crm.*`, `booking.*`, `attendance.*`, `memberships.*`, `payments.*`, `notifications.*`,
`analytics.*`) and the ownership rules are defined in
`docs/architecture/persistence-strategy.md` → *Database Schema Strategy* and *Module Data
Ownership*. Do not duplicate that list here.

A table belongs to exactly one module schema, owned by the module that owns the aggregate.

## Standard Columns

Every **tenant-owned** table (`ITenantOwned`) carries the following columns. The policy
behind each lives in `persistence-strategy.md`; this table is the concrete column contract.

| Column | Purpose | Reference |
|--------|---------|-----------|
| `TenantId` | Logical tenant isolation; present on all tenant-owned rows | `persistence-strategy.md` → *Tenant Enforcement*, `tenant-context.md` |
| `CreatedAtUtc` | Creation timestamp (UTC) | `persistence-strategy.md` → *Audit Fields* |
| `CreatedBy` | Creating actor | *Audit Fields* |
| `ModifiedAtUtc` | Last-modification timestamp (UTC) | *Audit Fields* |
| `ModifiedBy` | Last-modifying actor | *Audit Fields* |
| `RowVersion` | Optimistic concurrency token | `persistence-strategy.md` → *Concurrency Strategy* |

Additional columns for critical entities/workflows:

| Column | Purpose |
|--------|---------|
| `CorrelationId` | Cross-path traceability (request/command/event/job) |
| `IsDeleted` / soft-delete marker | Soft delete for business entities where recovery and audit history matter (`persistence-strategy.md` → *Soft Delete Strategy*) |

Append-only audit/event tables and transient technical records are exempt from the
soft-delete marker per the exceptions in *Soft Delete Strategy*.

## Identity and Keys

- Each aggregate root has a stable primary key. Prefer a typed identity value object
  (e.g. `readonly record struct BookingId`) mapped to a single column.
- Primary keys are non-reassignable. Do not reuse identity values across rows.
- `TenantId` is part of the logical access scope for every tenant-owned table; tenant-scoped
  uniqueness constraints include `TenantId` (e.g. unique `(TenantId, Slug)`).

## Value Object Mapping

- Immutable value objects map to **owned types** (one or more columns on the owner table),
  not separate tables, unless they form a genuine collection.
- Use **JSONB** only for bounded, flexible metadata — never as a substitute for the core
  relational model. See `data-access.md` → *JSONB Guidance*.
- Enumerated, bounded state sets are persisted as a stable representation (string or integer)
  owned by the module; the domain enum is the source of truth (`state-machines.md` for
  lifecycle transitions).

## Relationships

- **Within a module**, use normal relational foreign keys between owned tables.
- **Across modules**, there are **no cross-schema foreign keys** and no shared mutable
  entities. Reference another module's data by identifier only; coordinate through
  contracts/events. See `docs/architecture/module-boundaries.md` and
  `persistence-strategy.md` → *Module Data Ownership*.
- Cross-module consistency is eventual, coordinated by events, not distributed transactions.

## Indexing

- Index tenant-owned tables with `TenantId` leading the index where queries are
  tenant-scoped (the default). See `data-access.md` → *PostgreSQL Guidance*.
- Add indexes to support the module's actual query and uniqueness needs; do not pre-index
  speculatively.

## Read Models and Projections

Query-optimized projection tables (reporting/search/dashboard) are distinct from
transactional write tables. Ownership of the source transactional state stays with the
owning module even when analytics builds projections from its events. See
`persistence-strategy.md` → *Read Models* and `docs/architecture/reporting-and-analytics.md`.

## Per-Module Schema Details

This document defines cross-cutting conventions. Concrete per-module table designs live with
the module that owns them:

- domain shape and invariants: `docs/domain/aggregates.md`, `docs/domain/invariants.md`
- migrations and EF mappings: `src/Modules/<Name>/Infrastructure/Persistence/`
  (`persistence-strategy.md` → *Migrations Strategy*)

Document only **important or non-obvious** schema choices here or in the relevant module
documentation; routine tables follow the conventions above without per-table documentation.

## Governance Mapping

Architecture governance references for data-model decisions (for PR/ADR discussion), aligned
with `persistence-strategy.md` → *Architecture Governance Mapping*:

- `TRC-ARCH-PERSISTENCE` — architecture-level reference for persistence/data-model decisions.
- `INV-TENANCY-001` — tenant isolation enforcement in the data model.
- `INV-MODBOUND-001` — module-owned table boundaries (no cross-module/cross-schema FKs).
- `INV-AUDIT-001` — audit-column expectations.

These are architecture governance references, not domain workflow Trace IDs or domain
invariant IDs.

## Non-Goals

This document does not introduce data-model concerns explicitly excluded by
`persistence-strategy.md` → *Non-Goals*: event sourcing, database-per-tenant, distributed
transactions, or a microservice persistence split.
