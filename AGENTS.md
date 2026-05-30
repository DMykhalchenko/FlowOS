# AGENTS.md

## Project

FlowOS is a modular .NET platform for yoga studios and wellness businesses.

Build for a single studio first, but keep the architecture SaaS-ready from day one.

## AI / Codex Operating Rule

For any non-trivial AI-assisted work:

1. Read this file.
2. Read only the repository documentation relevant to the requested task.
3. Inspect the current implementation and repository format before proposing changes.
4. Select the appropriate specialization from `docs/ai/codex-specializations.md` when applicable.
5. Use reusable prompts from `docs/ai/prompts/` when they fit the task.

Repository documentation and current repository templates override memory, assumptions, or older instructions.

## Primary Reference Docs

Use these as routing references, not as mandatory reading for every task:

* Architecture process: `docs/architecture/domain-design-process.md`
* Stack: `docs/architecture/stack.md`
* Solution/module structure:

  * `docs/architecture/solution-structure.md`
  * `docs/architecture/module-boundaries.md`
* Persistence/EF Core/data model:

  * `docs/architecture/persistence-strategy.md`
  * `docs/architecture/data-model.md`
* Security/auth/privacy/tenancy:

  * `docs/architecture/security.md`
  * `docs/architecture/authorization-model.md`
  * `docs/architecture/privacy-and-compliance.md`
  * `docs/architecture/tenant-strategy.md`
* Error handling/localization:

  * `docs/architecture/error-handling.md`
  * `docs/architecture/localization.md`
* Testing:

  * `docs/architecture/testing-strategy.md`
* SDLC and delivery:

  * `docs/architecture/sdlc.md`
  * `docs/process/definition-of-done.md`
  * `docs/process/change-rules.md`
* GitHub PM and workflow:

  * `docs/process/project-management/github-project-management.md`
  * `docs/process/project-management/issue-traceability-rules.md`
  * `docs/process/project-management/collaboration-workflow.md`
  * `docs/process/project-management/codex-pm-operating-instructions.md`

## GitHub Work Item Rule

Before creating, updating, reviewing, or planning any Epic, Feature, Task, Bug, or PR:

* inspect `.github/ISSUE_TEMPLATE/*`
* inspect `.github/pull_request_template.md`
* inspect recent issues or PRs of the same type/category
* follow the current repository format exactly

Issue body links are not canonical hierarchy. GitHub Relations/Sub-issues are canonical.

PRs must close the exact implementation issue, not parent epics unless the epic is complete.

## Architecture Rules

For non-trivial domain work, start with:

1. Bounded context
2. Business workflow
3. Aggregate root
4. Entities and value objects
5. Domain events
6. Commands and queries
7. Typed errors
8. Tenant rules

Only then consider persistence, API, and UI.

Do not start from database tables, EF migrations, CRUD pages, DTOs, or UI forms.

## Development Rules

* Prefer modular monolith, not microservices.
* Tenant-owned data must include `TenantId` and be tenant-scoped by default.
* Cross-module business communication should prefer events, not direct coupling.
* Keep business logic out of controllers/pages/UI components.
* Keep platform billing separate from studio client payments.
* Make small, vertical, bounded changes.
* Update documentation in the same change when behavior, contracts, policies, or architecture change.
* Prefer constants over repeated literals.
* Prefer enums for bounded state sets.
* Prefer centralized dependency/build config via `.props` / `.targets`.
* Prefer PowerShell for automation scripts unless there is a strong reason not to.
* For PM/planning/task-management work, use `scripts/github` commands when available and report command evidence.

## Testing and Quality

* Code must be testable in isolated environments.
* Cover tenant isolation for critical tenant-scoped flows.
* Use `NSubstitute` for doubles; do not use `Moq`.
* Run relevant tests or state explicitly why they were not run.

## Product / UX Guardrails

* Custom branded website UI.
* Efficient admin UI.
* Mobile/responsive support.
* Light/dark themes.
* Avoid modal-first and dropdown-heavy UX when better alternatives exist.
* Follow:

  * `docs/product/ux-ia.md`
  * `docs/product/search-discovery.md`
  * `docs/ui/design-system.md`

## Forbidden Without Explicit Approval

Do not add:

* ABP
* Kubernetes
* microservices
* database-per-tenant
* full marketplace e-commerce scope
* native mobile app
* heavy enterprise framework
* Docker-only deployment assumptions

## Definition of Done

Use `docs/process/definition-of-done.md` as the source of truth.

Minimum completion gate:

1. Build passes, or reason is explicitly stated.
2. Relevant tests are added/updated and run, or reason is stated.
3. Tenant/module boundaries are respected.
4. Security-sensitive behavior is not weakened.
5. Related docs are updated when architecture, behavior, contracts, or policies change.
