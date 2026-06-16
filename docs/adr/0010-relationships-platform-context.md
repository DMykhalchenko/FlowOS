# ADR-0010: Relationships Platform Context (Teacher↔Student Graph)

- Status: Accepted
- Date: 2026-06-16
- Trace ID: TRC-ADR-0010
- Related: TRC-TEACHER-STUDENT-REL-001 (blueprint), DEC-031..035, RES-009 (trust-mechanism-spec), ADR-0001 (modular monolith), ADR-0002 (shared Postgres + TenantId)

## Context

M7 (epic #1079) requires a student feed driven by the teacher↔student relationship.
RES-009 mandates this relationship be **stored, not derived**, and **platform-scoped**
(`IPlatformOwned`, no `TenantId`) — the structural defense against studio capture.
No platform identity for the student exists today (only tenant-scoped `CRM.Client`),
and the relationship edge is symmetric between two facets, belonging to neither the
practitioner-only Practitioner context nor any tenant.

This introduces a third platform-scoped store and a new module boundary, which
crosses the "high architectural impact" threshold of the decision-log Operating
Rules — hence this ADR governs the precedent rather than a decision-log entry alone.

## Decision

Introduce a new platform-scoped bounded context **`Relationships`** with its own
`RelationshipsDbContext` (no `TenantId`, mirroring `PractitionerDbContext`).

It owns:
- **Two single-edge aggregates** — `TeacherToStudentEdge` and `StudentToTeacherEdge`,
  one per direction, each owned and severed by its source actor. Not one root holding
  both edges (avoids a lost-update on a single concurrency token contended by two
  actors; keeps each edge's authorization local to its owner).
- **`StudentProfile`** — the thin Student facet (`ActorId`, `DisplayName`, `Status`).
- The in-product **channel-right** (grant + revocation) on the teacher→student edge.

Cross-context rules (binding):
- `LinkedActorId : PlatformActorId?` on tenant-side `StudioInstructor` / `CRM.Client`
  is persisted as a **nullable scalar `Guid?` column** — a cross-context **join key,
  never an EF navigation or cross-context FK**. Resolution is via published query
  contract only.
- The student feed (`StudentFeedQuery`) is composed in the **Web composition root**,
  each leg calling only the owning module's published Application query handler — no
  module→module reference.
- Channel-right stores the grant only; delivery routes through Notifications'
  `INotificationChannel`. The edge never caches contact data (Article II).
- The "trusted-student" marking lives only on the platform edge; it must never be
  projected onto `CRM.Client` or be tenant-readable, and is never a Довіра/ranking
  signal.

## Considered Options

- New platform-scoped `Relationships` context owning the graph + thin StudentProfile (selected).
- Extend the Practitioner context with the graph + student facet (rejected — imports
  student concerns into a practitioner-only context; couples two facets).
- One aggregate root holding both directed edges (rejected — concurrency contention,
  conflates two independently-owned lifecycles).

## Consequences

Positive:
- RES-009 satisfied structurally: the bond lives outside any studio; no studio can
  appropriate it. Portable, platform-scoped.
- Clean symmetry teacher{StudioInstructor, PractitionerProfile} ↔
  student{CRM.Client, StudentProfile}; the consent principle (DEC-032) applies uniformly.
- Additive persistence — no migration rebuild; new module/DbContext follows the
  established per-module pattern.

Trade-offs:
- A third platform-scoped store and a new module to maintain.
- `StudentProfile`'s home may later consolidate into a `Person`/`UserAccount` facet
  aggregate (human-first model) — accepted for M7 scope.
- The new `RelationshipsDbContext` must be registered in `MigrationSmokeTests`
  (known fresh-migrate gap).
