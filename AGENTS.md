# AGENTS.md

## Project

Working title: `FlowOS`.

FlowOS is a modular .NET platform for yoga studios and wellness businesses.  
Build for a single studio now, but keep architecture SaaS-ready from day one.

## AI / Codex Guidance

For non-trivial AI-assisted work:

1. Read this file.
2. Read required architecture/process documentation for the task.
3. Select the appropriate specialization from:
   `docs/ai/codex-specializations.md`

Reusable prompts are located in:
`docs/ai/prompts/`

## Non-Negotiable Architecture Rules

1. Prefer modular monolith, not microservices.
2. Tenant-owned data must be tenant-aware (`TenantId`) and tenant-scoped by default.
3. Cross-module business communication should prefer events, not direct coupling.
4. Keep business logic out of controllers/pages/UI components.
5. Keep platform billing separate from studio client payments.
6. Do not introduce forbidden stack changes without explicit approval.

## Required Stack and Boundaries

- Canonical stack: `docs/architecture/stack.md`
- Persistence strategy (required for persistence/EF Core/migrations/tenant context/module boundary/data model changes):  
  `docs/architecture/persistence-strategy.md`
- Solution and module boundaries:  
  `docs/architecture/solution-structure.md`  
  `docs/architecture/module-boundaries.md`
- Domain-first process (before implementation):  
  `docs/architecture/domain-design-process.md`

## Security, Compliance, Tenancy

- Security baseline and auth model:  
  `docs/architecture/security.md`  
  `docs/architecture/authorization-model.md`
- GDPR/privacy requirements:  
  `docs/architecture/privacy-and-compliance.md`
- Tenant strategy and isolation rules:  
  `docs/architecture/tenant-strategy.md`

## Error Handling and Localization

- Domain returns stable error codes, never localized domain text.
- Localization is applied at API/UI/notification layers.
- Ukrainian is default UI/error language.
- Details:  
  `docs/architecture/error-handling.md`  
  `docs/architecture/localization.md`

## Development Rules

1. Inspect current structure and identify owning module first.
2. Make small, vertical, bounded changes.
3. Avoid cross-module shortcuts and hidden architectural shifts.
4. Update documentation in the same change when behavior/contracts/policies change.
5. Prefer constants over repeated literals and enums for bounded state sets.
6. Prefer centralized dependency/build config via `.props` / `.targets`.
7. Prefer PowerShell for automation scripts unless a strong reason exists.
8. For runtime settings use typed options and reload support where appropriate.

## Testing and Quality

- All code must be testable in isolated environments.
- Cover tenant isolation for critical tenant-scoped flows.
- Use `NSubstitute` for doubles; do not use `Moq`.
- Testing strategy and quality gates:  
  `docs/architecture/testing-strategy.md`

## Delivery and Governance

- SDLC, release model, versioning, governance:  
  `docs/architecture/sdlc.md`
- GitHub planning/workflow/process:  
  `docs/planning/development-roadmap.md`  
  `docs/planning/github-workflow.md`  
  `docs/process/project-management/github-project-management.md`
- Tooling/runtime execution limitations and fallbacks:  
  `docs/process/tooling-limitations.md`

## GitHub PM / Delivery Planning Rules for Codex

- Before implementation, inspect the linked GitHub issue and repository PM docs.
- Do not start non-trivial development unless the issue:
  - exists
  - is assigned to the correct GitHub Project
  - has a milestone or explicit `no-milestone` justification
  - has `Status = Ready` or `Status = In Progress`
  - has `Readiness = Ready`
  - has `Iteration` assigned for active delivery
  - has parent/sub-issue relation when `Feature`/`Task`
  - has dependencies reviewed
  - has Trace IDs or explicit `N/A`
  - has acceptance criteria
  - has test expectations
  - has tenant/security/privacy impact stated
- If any required PM field is missing, stop and report the gap instead of implementing.
- For M1 work, verify M0 gates first.
- Issue body links are not canonical hierarchy; GitHub Relations/Sub-issues are canonical.
- PRs must close the exact implementation issue, not parent epics unless the epic is complete.

## Product/UX Scope Guardrails

- Custom branded website UI; admin UI consistent and efficient.
- Mobile/responsive + light/dark themes are mandatory.
- Avoid modal-first UX and dropdown-heavy UX where better alternatives exist.
- SEO/local discoverability and social integrations are part of product direction.
- References:  
  `docs/product/ux-ia.md`  
  `docs/product/search-discovery.md`  
  `docs/ui/design-system.md`

## Forbidden Without Explicit Approval

Do not add:

- ABP
- Kubernetes
- microservices
- database-per-tenant
- full marketplace e-commerce scope
- native mobile app
- heavy enterprise framework
- Docker-only deployment assumptions

## Definition of Done (Minimum)

A task is done only when:

1. Build passes (or reason is explicitly stated).
2. Relevant tests are added/updated and run (or reason is stated).
3. Tenant/module boundaries are respected.
4. Security-sensitive behavior is not weakened.
5. Related docs are updated when architecture/behavior/contracts changed.
