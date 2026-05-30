# FlowOS Architecture/Domain Next Issue Drafts

## Usage Notes
- These are GitHub-ready issue body drafts aligned with `.github/ISSUE_TEMPLATE/epic.yml`, `.github/ISSUE_TEMPLATE/task.yml`, and `.github/pull_request_template.md`.
- Create the Epic first, then create Tasks and set their `Parent Epic` links.
- Milestone names use repository canonical values from `docs/process/project-management/github-bootstrap-m0-m1.md`.

---

## Issue Draft 1

### Title
`[Epic] Architecture Foundation for M0/M1`

### Type
Epic

### Parent Epic
N/A (top-level epic)

### Milestone recommendation
`M0 - Foundation & Pre-MVP Setup`

### Labels
`type:epic`, `area:architecture`, `milestone:m0`, `priority:high`

### Trace ID
Trace Scope: `ARCH-PERSISTENCE-001`, `ARCH-EVENTING-RELIABILITY-001`, `DOMAIN-VSLICE-BOOKING-001`, `ARCH-DOC-LINKS-001`

### Context
FlowOS has baseline ADRs (`0001`..`0004`) and a defined eventing baseline. Before and during first vertical slice implementation, remaining architecture/domain foundation documentation and traceability alignment must be completed to keep implementation domain-first, tenant-safe, and PR-governed.

### Business/technical outcome
Establish a complete, implementation-guiding architecture/domain documentation baseline for M0/M1 that enables linked, traceable, reviewable PR execution without hidden architecture shifts.

### Scope
- Define persistence strategy document aligned with ADR-0002 and tenant/module boundaries.
- Define outbox/inbox reliability guidelines aligned with ADR-0003 and eventing baseline.
- Define first vertical slice domain blueprint using required domain-design order.
- Validate architecture/doc link integrity and future-reference hygiene.
- Ensure all child issue bodies include PR and traceability requirements aligned to repository templates.

### Non-goals
- No code implementation or migrations.
- No changes to existing architecture decisions/ADRs.
- No introduction of external broker, microservices, or database-per-tenant model.
- No direct GitHub issue creation in this task.

### Child issues
- `[Task] Document persistence strategy`
- `[Task] Document outbox/inbox and integration reliability guidelines`
- `[Task] Design first vertical slice domain blueprint`
- `[Task] Validate architecture documentation links and PR traceability checks`

### Traceability rules
- Each child task must include explicit `Trace ID` section.
- PRs linked to child tasks must populate Traceability fields: Trace IDs, Invariants, Events, Tests added/updated.
- Tenant/security/audit impact must be stated in issue and verified in PR Scope section.
- No milestone closure without documented coverage status for all epic trace IDs.

### Definition of Done
- All child tasks are completed and linked to this epic.
- Required documents exist at approved paths.
- Traceability and PR-body requirements are explicitly included in each child issue.
- No architecture decision changed without ADR.
- Documentation references are validated and either fixed or tracked as open questions.

### Tenant/security/privacy impact
High governance impact: this epic enforces tenant-scoped design and review discipline across persistence/eventing/domain documentation.

### Audit impact
Improves audit readiness by requiring explicit audit-impact treatment in all child issue and PR templates.

### Events/invariants impact
Defines documentation work that clarifies eventing reliability and first-slice invariants; no runtime event contract change in this planning item.

### Test expectations
Planning/documentation-only in this epic draft. Child implementation PRs must include commands run or explicit reason not run.

### Documentation impact
Creates planning artifact for architecture/domain documentation tasks and strengthens traceability expectations.

### PR requirements
PR must follow `.github/pull_request_template.md` and include Related Issues, Traceability, Testing, Documentation Updates, and Risk / Rollback Notes.

### Related documents
- `docs/architecture/sdlc.md`
- `docs/architecture/stack.md`
- `docs/architecture/solution-structure.md`
- `docs/architecture/domain-design-process.md`
- `docs/architecture/module-boundaries.md`
- `docs/architecture/tenant-strategy.md`
- `docs/architecture/security.md`
- `docs/architecture/eventing.md`
- `docs/process/project-management/github-project-management.md`
- `docs/process/project-management/issue-traceability-rules.md`
- `docs/process/project-management/collaboration-workflow.md`
- `docs/process/project-management/github-bootstrap-m0-m1.md`
- `docs/adr/0001-adopt-modular-monolith.md`
- `docs/adr/0002-use-shared-postgresql-with-tenantid-isolation.md`
- `docs/adr/0003-use-wolverine-for-application-messaging.md`
- `docs/adr/0004-define-module-boundary-and-contract-model.md`

---

## Issue Draft 2

### Title
`[Task] Document persistence strategy`

### Type
Task

### Parent Epic
`[Epic] Architecture Foundation for M0/M1` (link after epic creation)

### Milestone recommendation
`M0 - Foundation & Pre-MVP Setup`

### Labels
`type:task`, `area:architecture`, `area:persistence`, `priority:high`, `docs`

### Trace ID
`ARCH-PERSISTENCE-001`

### Context
Stack and tenancy docs already establish PostgreSQL + EF Core + Npgsql with shared DB and TenantId isolation. A dedicated persistence strategy document is required to convert these baselines into implementation-governing rules for module-owned persistence and reliability constraints.

### Scope
Create `docs/architecture/persistence-strategy.md` covering:
- PostgreSQL / EF Core / Npgsql
- shared database + `TenantId` isolation
- DbContext per module decision
- schema per module
- module-owned persistence
- migrations ownership
- `TenantId` enforcement
- audit fields
- soft delete
- optimistic concurrency
- transactions
- read models
- PostgreSQL full text search
- media metadata vs `IMediaStorage`
- testing expectations

### Non-goals
- No schema implementation or EF migrations.
- No new framework introduction.
- No database-per-tenant.
- No distributed transactions design.

### Acceptance criteria
- `docs/architecture/persistence-strategy.md` exists.
- Content aligns with existing stack/tenant/module/eventing architecture docs.
- No new framework introduced.
- No database-per-tenant assumptions.
- No distributed transactions assumptions.
- Tenant/security/audit impacts are explicitly documented.
- PR body follows `.github/pull_request_template.md`.

### Tenant/security/privacy impact
Must explicitly document tenant-scope defaults (`TenantId` on tenant-owned data), anti-leakage query/write policies, and privacy-sensitive data handling boundaries in persistence decisions.

### Audit impact
Must define baseline audit persistence fields/behavior for critical flows, including actor/time/tenant/correlation support expectations.

### Events/invariants impact
Must describe how persistence supports invariant enforcement and event publication consistency without cross-module data ownership violations.

### Test expectations
Document required tests for:
- tenant isolation in critical tenant-scoped queries/commands
- optimistic concurrency conflict handling
- soft-delete behavior
- module-boundary persistence ownership
Include expected command(s) to run in future PR or explicit reason not run.

### Documentation impact
Adds new architecture source-of-truth: `docs/architecture/persistence-strategy.md`.

### PR requirements
PR must follow `.github/pull_request_template.md` and include Related Issues, Traceability, Testing, Documentation Updates, and Risk / Rollback Notes.

### Related documents
- `docs/adr/0002-use-shared-postgresql-with-tenantid-isolation.md`
- `docs/architecture/tenant-strategy.md`
- `docs/architecture/module-boundaries.md`
- `docs/architecture/eventing.md`
- `docs/architecture/stack.md`
- `docs/architecture/security.md`

---

## Issue Draft 3

### Title
`[Task] Document outbox/inbox and integration reliability guidelines`

### Type
Task

### Parent Epic
`[Epic] Architecture Foundation for M0/M1` (link after epic creation)

### Milestone recommendation
`M0 - Foundation & Pre-MVP Setup`

### Labels
`type:task`, `area:architecture`, `area:eventing`, `priority:high`, `docs`

### Trace ID
`ARCH-EVENTING-RELIABILITY-001`

### Context
`docs/architecture/eventing.md` references separate reliability guidance and currently points to `docs/architecture/integration-guidelines.md`. A dedicated and repository-consistent reliability document is needed to define outbox/inbox behavior, idempotency, and tenant-safe message handling using Wolverine in modular monolith boundaries.

### Scope
Create `docs/architecture/integration-guidelines.md` (chosen to match existing reference in `eventing.md`) and cover:
- outbox purpose
- inbox/deduplication purpose
- message IDs
- correlation/causation IDs
- retry behavior
- dead-letter handling
- replay rules
- tenant context preservation
- idempotency rules
- relation to Wolverine
- relation to `docs/architecture/eventing.md`

### Non-goals
- No external broker introduction.
- No microservices assumptions.
- No runtime messaging implementation in this task.

### Acceptance criteria
- `docs/architecture/integration-guidelines.md` exists.
- `docs/architecture/eventing.md` links to final chosen document path.
- No external broker introduced.
- No microservices assumptions introduced.
- Payment/webhook idempotency expectations are explicit.
- PR body follows `.github/pull_request_template.md`.

### Tenant/security/privacy impact
Must specify tenant context propagation/validation for retries, replay, dead-letter recovery, and webhook normalization paths.

### Audit impact
Must include required metadata retention expectations (`EventId`, `CorrelationId`, timestamps, tenant context) for operational replay and incident analysis.

### Events/invariants impact
Defines reliability rules for event handling and deduplication to preserve invariants under retries/duplicates without changing current architecture decisions.

### Test expectations
Document required tests for:
- idempotent processing under duplicate delivery
- retry/dead-letter behavior
- tenant-context preservation across retries/replays
- payment/webhook duplicate safety
Include expected command(s) to run in future PR or explicit reason not run.

### Documentation impact
Adds/updates architecture reliability guidance and keeps `eventing.md` cross-reference current.

### PR requirements
PR must follow `.github/pull_request_template.md` and include Related Issues, Traceability, Testing, Documentation Updates, and Risk / Rollback Notes.

### Related documents
- `docs/adr/0003-use-wolverine-for-application-messaging.md`
- `docs/architecture/eventing.md`
- `docs/architecture/tenant-strategy.md`
- `docs/architecture/security.md`

---

## Issue Draft 4

### Title
`[Task] Design first vertical slice domain blueprint`

### Type
Task

### Parent Epic
`[Epic] Architecture Foundation for M0/M1` (link after epic creation)

### Milestone recommendation
`M1 - Core Operations MVP`

### Labels
`type:task`, `area:domain`, `area:booking`, `priority:high`, `docs`

### Trace ID
`DOMAIN-VSLICE-BOOKING-001`

### Context
Domain design process defines first vertical slice path (`Tenant -> Client -> Class/Schedule -> Booking -> Attendance -> Membership Usage -> Notification`) and requires domain-first sequencing. A dedicated blueprint document is needed before implementation work to prevent CRUD-first or schema-first drift.

### Scope
Create `docs/domain/vertical-slice-booking.md` and include, in required order:
1. bounded context
2. ubiquitous language
3. business workflow
4. aggregate root
5. entities and value objects
6. domain events
7. commands and queries
8. typed errors
9. tenant rules
10. persistence/API/UI impact

Must cover:
- module responsibilities
- invariants
- events
- commands
- queries
- errors
- tenant rules
- security/privacy/audit impact
- testing expectations
- open questions

### Non-goals
- No EF migration or table-first design.
- No implementation code.
- No architecture decision changes.

### Acceptance criteria
- `docs/domain/vertical-slice-booking.md` exists.
- Domain-first (not CRUD-first) structure is followed.
- No EF migration/database table design starts the work.
- Module ownership is clear.
- Tenant isolation rules are explicit.
- Events and invariants are documented.
- PR body follows `.github/pull_request_template.md`.

### Tenant/security/privacy impact
Must explicitly define tenant-owned boundaries and anti-cross-tenant behavior in all slice workflows, including role/authorization touchpoints and privacy-sensitive data handling.

### Audit impact
Must identify auditable actions/events and expected audit context for booking-attendance-membership-notification chain.

### Events/invariants impact
Primary output is invariant/event definition for the first vertical slice and corresponding command/query boundaries per module.

### Test expectations
Document required tests for:
- aggregate invariants
- tenant isolation on critical flows
- event emission/reaction expectations
- typed error behavior
- module boundary enforcement
Include expected command(s) to run in future PR or explicit reason not run.

### Documentation impact
Adds first vertical slice domain blueprint under `docs/domain/` as prerequisite reference for implementation tasks.

### PR requirements
PR must follow `.github/pull_request_template.md` and include Related Issues, Traceability, Testing, Documentation Updates, and Risk / Rollback Notes.

### Related documents
- `docs/architecture/domain-design-process.md`
- `docs/architecture/module-boundaries.md`
- `docs/architecture/eventing.md`
- `docs/architecture/tenant-strategy.md`
- `docs/architecture/security.md`

---

## Issue Draft 5

### Title
`[Task] Validate architecture documentation links and PR traceability checks`

### Type
Task

### Parent Epic
`[Epic] Architecture Foundation for M0/M1` (link after epic creation)

### Milestone recommendation
`M0 - Foundation & Pre-MVP Setup`

### Labels
`type:task`, `area:architecture`, `area:process`, `priority:medium`, `docs`

### Trace ID
`ARCH-DOC-LINKS-001`

### Context
Architecture and ADR docs currently include references that can become stale or point to future documents. PR quality is enforced by `.github/pull_request_template.md`, so issue-level traceability and documentation references must be validated before deeper M0/M1 execution.

### Scope
Review and align:
- `docs/architecture/eventing.md` references
- `docs/adr/*` related document links
- `docs/architecture/*.md` links to newly created documents
- `.github/pull_request_template.md` required body sections
- issue templates in `.github/ISSUE_TEMPLATE/*`

### Non-goals
- No architecture decision changes without ADR.
- No feature implementation.
- No policy expansion beyond existing governance docs.

### Acceptance criteria
- Broken links are fixed or listed as open questions.
- Future-document links are clearly marked or replaced.
- PR traceability requirements are documented in issue bodies.
- No architecture decision changed without ADR.

### Tenant/security/privacy impact
Indirect but required: ensures governance artifacts consistently enforce tenant/security/privacy review in future issues and PRs.

### Audit impact
Improves auditability of delivery process by validating traceability and PR evidence requirements across templates/docs.

### Events/invariants impact
May update cross-references to event/invariant documentation expectations; does not change event/invariant definitions by itself.

### Test expectations
Planning/documentation-only task. Validate links and template consistency; no runtime tests required.

### Documentation impact
Updates process/architecture docs or records open questions for unresolved references.

### PR requirements
PR must follow `.github/pull_request_template.md` and include Related Issues, Traceability, Testing, Documentation Updates, and Risk / Rollback Notes.

### Related documents
- `docs/architecture/eventing.md`
- `docs/adr/0001-adopt-modular-monolith.md`
- `docs/adr/0002-use-shared-postgresql-with-tenantid-isolation.md`
- `docs/adr/0003-use-wolverine-for-application-messaging.md`
- `docs/adr/0004-define-module-boundary-and-contract-model.md`
- `.github/pull_request_template.md`
- `.github/ISSUE_TEMPLATE/epic.yml`
- `.github/ISSUE_TEMPLATE/task.yml`
- `docs/process/project-management/issue-traceability-rules.md`
- `docs/process/project-management/github-project-management.md`
