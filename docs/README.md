# FlowOS Documentation Map

## Purpose

This folder contains the baseline documentation required for FlowOS pre-initialization.

The goal is to make architecture and implementation decisions explicit before solution scaffolding starts.

## Structure

- `architecture/stack.md` - canonical technology stack and constraints.
- `architecture/architecture.md` - target architecture boundaries and module ownership.
- `architecture/saas-readiness.md` - tenant-aware and SaaS-evolution checklist.
- `architecture/domain-design-process.md` - pragmatic DDD process and domain modeling order.
- `architecture/error-handling.md` - result/error model and failure handling rules.
- `architecture/localization.md` - language strategy and localization boundaries.
- `architecture/security.md` - security model, trust boundaries, and protections.
- `architecture/testing-strategy.md` - canonical automation-first testing strategy and quality gates.
- `architecture/tenant-strategy.md` - tenant isolation and tenant-aware architecture policy.
- `architecture/data-access.md` - EF Core/PostgreSQL data-access policies.
- `architecture/integration-guidelines.md` - integration/webhook/idempotency principles.
- `architecture/deployment.md` - environment and deployment flow baseline.
- `architecture/backup-and-recovery.md` - backup, retention, RPO/RTO, recovery guidance.
- `architecture/coding-standards.md` - C# coding standards and readability rules.
- `architecture/generic-patterns.md` - recommended generic patterns and boundaries.
- `architecture/feature-flags.md` - feature-flag strategy with Microsoft.FeatureManagement.
- `architecture/sdlc.md` - SDLC, release, versioning, branching, and governance model.
- `architecture/solution-structure.md` - .NET solution layout, project boundaries, and dependency rules.
- `architecture/module-boundaries.md` - ownership and dependency boundaries per module.
- `architecture/eventing.md` - event taxonomy, payload/versioning, idempotency, and outbox policy.
- `architecture/authorization-model.md` - roles, scopes, permissions, and policy model.
- `architecture/extensibility.md` - provider-based extensibility strategy and constraints.
- `architecture/notification-architecture.md` - notification model, channels, retries, and deduplication.
- `architecture/telegram-bot-runtime.md` - Telegram Bot runtime architecture: update processing, routing, localization, configuration, and integration boundaries.
- `architecture/state-machines.md` - state transition strategy for critical domain lifecycles.
- `architecture/reporting-and-analytics.md` - reporting and analytics model with MVP constraints.
- `architecture/privacy-and-compliance.md` - privacy categories and compliance readiness rules.
- `architecture/api-versioning.md` - API versioning and deprecation strategy.
- `architecture/search-strategy.md` - PostgreSQL-first search strategy and evolution criteria.
- `architecture/data-retention.md` - retention recommendations and deletion/anonymization strategy.
- `architecture/upgrade-strategy.md` - dependency/framework upgrade process and rollback planning.
- `planning/development-roadmap.md` - milestone-based development order and release outputs.
- `planning/github-workflow.md` - GitHub milestones/issues/projects/releases operating workflow.
- `planning/first-vertical-slice.md` - detailed first end-to-end implementation slice.
- `domain/ubiquitous-language.md` - core domain language and term boundaries.
- `domain/bounded-contexts.md` - initial bounded contexts and ownership rules.
- `domain/context-map.md` - inter-context relationships and boundary contracts.
- `domain/workflows.md` - business workflows, lifecycle transitions, and failure paths.
- `domain/events.md` - event catalog by bounded context and contract requirements.
- `domain/aggregates.md` - aggregate boundaries, invariants, and domain-event ownership.
- `domain/commands-and-queries.md` - application command/query contracts by bounded context.
- `domain/read-models.md` - query-side projections/view models for UX and reporting.
- `domain/invariants.md` - business invariant registry with severity and error-code mapping.
- `domain/policies.md` - cross-aggregate decision policies and orchestration rules.
- `domain/decision-log.md` - open/proposed/decided domain and architecture decisions tracker.
- `domain/domain-glossary-status.md` - term stability map (stable/provisional/conflict-prone).
- `domain/traceability-matrix.md` - workflow-to-invariants/commands/events/tests/milestones trace links.
- `product/ux-ia.md` - required public/client/admin UX structure.
- `product/personas-and-workflow-journeys.md` - primary personas and cross-channel workflow journeys.
- `product/information-architecture.md` - route groups, workspace navigation, role visibility, and Telegram handoff model.
- `product/branding.md` - product naming and branding rules.
- `product/search-discovery.md` - SEO/GEO and search discoverability baseline.
- `product/mvp-scope.md` - what is included and deferred for MVP.
- `product/out-of-scope.md` - explicitly excluded architecture/product scope.
- `product/risks-and-assumptions.md` - product, technical, and operational risk baseline.
- `product/licensing-and-monetization.md` - licensing, editions, SaaS, and monetization strategy.
- `product/growth-and-external-integrations.md` - growth funnel, SEO, analytics, attribution, provider integration, consent, revocation, and tenant-scoped integration blueprint.
- `ui/README.md` - UI documentation ownership map and Web UI blueprint index.
- `ui/design-system.md` - initial UI design system direction for website and admin.
- `ui/information-architecture.md` - UI shell and route guard guidance derived from product IA.
- `ui/page-specifications.md` - page inventory and page behavior blueprint.
- `ui/component-catalog.md` - reusable UI component catalog and state contract.
- `ui/authentication-authorization.md` - authentication, authorization, route guard, and tenant-context UX.
- `ui/cross-channel-experience.md` - Web and Telegram channel responsibilities, account linking, tenant context, and deep-link UX.
- `ui/telegram-experience.md` - Telegram conversational UX, commands, message templates, confirmations, notification preferences, and audit rules.
- `ui/data-access-patterns.md` - UI data access, pagination, caching, mutation, and error handling patterns.
- `ui/accessibility-responsive.md` - accessibility and responsive behavior baseline.
- `domains/gamification.md` - tenant-configurable gamification, rewards, progression, challenge, anti-abuse, and analytics framework.
- `domains/shop.md` - mini shop scope and boundaries.
- `quality/testing-strategy.md` - compact testing checklist aligned with the canonical architecture testing strategy.
- `process/context-routing.md` - knowledge ownership model, command/task routing, role and team context routing.
- `process/definition-of-done.md` - completion criteria.
- `process/change-rules.md` - change policy and guardrails.
- `process/bug-reporting.md` - bug report fields, triage, severity, and closure workflow.
- `process/project-management/github-project-management.md` - GitHub project workflow, hierarchy, and operating model.
- `process/project-management/milestones-roadmap.md` - initial milestones and target dates.
- `process/project-management/label-taxonomy.md` - label system for type/priority/domain/severity.
- `process/project-management/issue-traceability-rules.md` - how issues/PRs must reference domain Trace IDs.
- `operations/observability-audit.md` - logs, telemetry, and audit rules.
- `operations/health-checks.md` - liveness/readiness/deep checks and degradation policy.
- `security/social-auth.md` - social registration/login, account linking, and auth safety rules.
- `security/security-baseline.md` - minimum security and privacy controls.
- `security/audit-system.md` - mandatory audit system scope, integrity, access, and compliance rules.
- `patterns/tenant-patterns.md` - mandatory tenant isolation patterns.
- `patterns/event-patterns.md` - event-driven integration patterns between modules.
- `patterns/efcore-patterns.md` - EF Core and PostgreSQL conventions.
- `patterns/payment-patterns.md` - LiqPay and payment domain patterns.
- `patterns/blazor-patterns.md` - Blazor UI composition and anti-patterns.
- `patterns/error-handling-localization-patterns.md` - unified error handling with mandatory Ukrainian localization.
- `patterns/dotnet-generics-patterns.md` - .NET generics usage guidelines.
- `patterns/development-coding-rules.md` - constants/enums and baseline coding rules.

## Update Rules

- Keep this documentation aligned with `AGENTS.md`.
- If architecture direction changes, update `stack.md` and related pattern files in the same change.
- If a module contract changes, reflect the change in `architecture.md`.
- If tenant or security behavior changes, update `saas-readiness.md` and related pattern files.
