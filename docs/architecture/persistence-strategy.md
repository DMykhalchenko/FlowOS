# Persistence Strategy

Trace ID: TRC-PERSISTENCE-001


## Purpose

This document defines how FlowOS persists data while preserving modular boundaries, tenant isolation, auditability, maintainability, and SaaS readiness.

## Persistence Principles

FlowOS persistence follows these principles:

- domain-first design
- persistence follows domain behavior and invariants
- module-owned data and clear ownership boundaries
- tenant-aware storage and processing by default
- auditability by default for critical operations

Database schema is a consequence of domain design.

## Database Platform

FlowOS persistence uses:

- PostgreSQL
- EF Core
- Npgsql

This aligns with the canonical stack and accepted architecture decisions:

- `docs/architecture/stack.md`
- `docs/adr/0002-use-shared-postgresql-with-tenantid-isolation.md`
- `docs/adr/0004-define-module-boundary-and-contract-model.md`

## Shared Database Strategy

FlowOS uses a single shared PostgreSQL database with logical tenant isolation by `TenantId`.

Rules:

- no database-per-tenant in the initial architecture
- tenant-owned reads/writes are tenant-scoped by default
- tenant context is required in jobs and events
- enterprise-grade stronger isolation models are possible only via a new ADR

Rationale:

- lower operational complexity and cost for current product stage
- faster delivery in a modular monolith
- preserves a controlled evolution path for future enterprise requirements

## Module Data Ownership

Each module owns its persistence model and tables.

Examples:

- CRM owns `Leads`, `Clients`
- Booking owns `Bookings`, `Waitlists`
- Memberships owns `Memberships`, `MembershipUsage`
- Payments owns `Payments`, `Refunds`

Ownership rules:

- no foreign module writes into another module's owned tables
- no direct table ownership overlap between modules
- no shared mutable entities across module boundaries

Cross-module workflows must use contracts/events rather than direct data writes.

## DbContext Strategy

### Option A: Single DbContext

Pros:

- one model snapshot
- one migrations pipeline

Cons:

- weaker module isolation
- higher coupling across modules
- greater migration conflict risk
- harder module-level testing and ownership clarity

### Option B: DbContext per module

Pros:

- stronger module isolation
- clearer migrations ownership
- higher module autonomy
- easier focused testing

Cons:

- more DbContext registrations and migration sets to manage

### Decision

Prefer DbContext per module.

Modules interact through contracts/events and application boundaries, not shared EF entities.

## Database Schema Strategy

The concrete table shape and column conventions that result from this strategy — standard
tenant-scoped columns, keys, value-object mapping, relationships, and indexing — are
documented in `docs/architecture/data-model.md`.

Preferred approach: schema per module.

Examples:

- `crm.*`
- `booking.*`
- `attendance.*`
- `memberships.*`
- `payments.*`
- `notifications.*`
- `analytics.*`

Advantages:

- explicit ownership and separation
- easier permission and review boundaries
- lower accidental coupling risk
- clearer migration and troubleshooting scope

## Tenant Enforcement

Mandatory rules:

- every tenant-owned entity contains `TenantId`
- queries are tenant-scoped by default
- background jobs run with explicit tenant context
- events preserve tenant context and include `TenantId` when tenant-owned
- tenant context enforcement starts from shared application contracts/guards (`docs/architecture/tenant-context.md`) and is then enforced in persistence adapters

Examples:

- `booking.Booking` stores `TenantId` and is always queried by tenant scope
- membership expiration job executes with explicit `TenantId`
- `PaymentSucceeded` event includes `TenantId` for tenant-safe consumers

## Audit Fields

Standard audit fields for persisted entities:

- `CreatedAtUtc`
- `CreatedBy`
- `ModifiedAtUtc`
- `ModifiedBy`

Additional fields for critical entities/workflows:

- `CorrelationId`
- `TenantId`

Usage expectations:

- support traceability across request, command, event, and job paths
- preserve actor and time provenance for security and compliance review

## Soft Delete Strategy

Evaluated:

- hard delete
- soft delete

Decision:

Use soft delete for business entities where recovery and audit history matter.

Examples:

- `Client`
- `Booking`
- `Membership`

Exceptions:

- technical transient records and append-only audit/event logs may use lifecycle-specific retention or hard-delete policies where business recovery is not required and policy allows it

## Concurrency Strategy

FlowOS uses optimistic concurrency.

Use one of:

- `RowVersion`
- EF Core concurrency tokens

Conflict handling:

- detect write conflicts at save time
- return stable domain/application error codes
- require client/application retry or explicit conflict resolution flow

## Transactions

Use database transactions around aggregate modifications to keep local invariants consistent.

For cross-module workflows:

- use event-driven coordination
- accept eventual consistency where appropriate

Do not introduce distributed transactions.

## Read Models

FlowOS distinguishes write and read concerns:

- write model: domain aggregates and transactional state
- read model: query-optimized projections for reporting/search/dashboard

Analytics may build projections from module events while preserving module ownership of source transactional state.

## Search Strategy

Initial strategy: PostgreSQL Full Text Search.

Explicitly not adopted initially:

- Elasticsearch
- OpenSearch
- Meilisearch

## Migrations Strategy

Migration ownership is module-local.

Rules:

- migrations are owned by the module that owns the data
- migrations are reviewed before merge
- destructive migrations require rollback plan

Expected structure example:

```text
Modules/
  Booking/
    Infrastructure/
      Persistence/
        Migrations/
```

## Media Storage

Governed by ADR-0011 (port + adapters, through-app, private R2) and DEC-038.

Binary media is stored via the **`IMediaStore`** port (in the `FlowOS.Media` infra
capability). Adapters:

- `FilesystemMediaStore` — dev/interim only (not the durable production path).
- `R2MediaStore` — target: **private** Cloudflare R2 bucket (free-tier), served
  through-app.

Metadata: there is **no `MediaAsset` table for MVP**. The asset reference
(`MediaRef` = opaque key + variants) is stored **inline on the owning aggregate**
(platform-scoped for avatars; tenant-scoped for product images), so scope is
inherited from the owner and the store stays scope-agnostic. A tracked `MediaAsset`
record + lifecycle (orphan GC, dedup) is deferred — promote to a `Media` module only
if asset lifecycle demands it (the `IMediaStore` port makes that non-disruptive).

Isolation: media keys are non-enumerable; `GET /media/{ref}` resolves the owning
aggregate and applies the tenant/platform scope guard before streaming. Cross-tenant
and tenant↔platform media-isolation tests are required (see ADR-0011 follow-ups).

## Security Considerations

Persistence security baseline:

- avoid storing secrets in database rows where possible
- encrypt credentials/sensitive integration values where applicable
- verify tenant isolation behavior in code and tests
- protect audit trails from unauthorized mutation/access

This complements platform security controls in `docs/architecture/security.md`.

## Testing Expectations

Required persistence-focused tests include:

- tenant isolation tests
- persistence mapping tests
- migration validation tests
- concurrency behavior tests
- audit field population tests

## Architecture Governance Mapping

This section aligns persistence architecture concerns to existing canonical domain traceability and invariant IDs.

Architecture governance references (for PR/ADR discussion):

- `TRC-ARCH-PERSISTENCE`: architecture-level reference for persistence strategy decisions in this document.
- `INV-TENANCY-001`: architecture-level reference for tenant isolation enforcement in persistence.
- `INV-MODBOUND-001`: architecture-level reference for module-owned persistence boundaries.
- `INV-AUDIT-001`: architecture-level reference for persistence auditability expectations.

These are architecture governance references, not domain workflow Trace IDs and not domain invariant IDs.

Canonical mapping for implementation traceability:

- persistence tenant isolation and tenant-scoped data access:
  - `TRC-001`
  - `INV-X-001`
  - `INV-X-003`
  - `INV-X-004`
- tenant lifecycle and tenant-owned data scope:
  - `TRC-001`
  - `INV-TEN-001`
  - `INV-TEN-002`
  - `INV-TEN-003`
- module-owned persistence boundaries:
  - `docs/architecture/module-boundaries.md`
  - `docs/adr/0004-define-module-boundary-and-contract-model.md`
- auditability requirements for critical persistence transitions:
  - `INV-X-004`
- event tenant context in persistence-adjacent workflows:
  - `INV-X-003`

## Non-Goals

This strategy does not introduce:

- event sourcing
- database-per-tenant
- distributed transactions
- microservice persistence split
