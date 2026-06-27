# FlowOS Documentation Map

## Purpose

Single index of all FlowOS documentation. Read this file first before looking for any doc — use it to find the right source rather than guessing paths.

## Update Rules

- Keep this index aligned with the actual files in `docs/`.
- When adding a new doc, add a line here in the same commit.
- If architecture direction changes, update `stack.md` and related pattern files in the same change.
- If a module contract changes, reflect the change in `architecture.md`.
- If tenant or security behavior changes, update `saas-readiness.md` and related pattern files.

---

## Architecture

- `architecture/stack.md` — canonical technology stack and constraints
- `architecture/architecture.md` — target architecture boundaries and module ownership
- `architecture/solution-structure.md` — .NET solution layout, project boundaries, and dependency rules
- `architecture/module-boundaries.md` — ownership and dependency boundaries per module
- `architecture/domain-design-process.md` — pragmatic DDD process and domain modeling order
- `architecture/persistence-strategy.md` — module-owned persistence, DbContext per module, schema per module, tenant-scoped queries
- `architecture/data-model.md` — concrete table/column conventions: standard tenant-scoped columns, keys, value-object mapping, relationships, indexing
- `architecture/eventing.md` — event taxonomy, payload/versioning, idempotency, and outbox policy
- `architecture/error-handling.md` — result/error model and failure handling rules
- `architecture/localization.md` — language strategy and localization boundaries
- `architecture/authorization-model.md` — roles, scopes, permissions, and policy model
- `architecture/tenant-strategy.md` — tenant isolation and tenant-aware architecture policy
- `architecture/tenant-context.md` — tenant context abstractions, scoped guards, and middleware
- `architecture/saas-readiness.md` — tenant-aware and SaaS-evolution checklist
- `architecture/notification-architecture.md` — notification model, channels, retries, and deduplication
- `architecture/backend-capability-architecture.md` — backend capability coverage matrix for UX, channels, public exposure, integrations, analytics, and product extensions (#370)
- `architecture/state-machines.md` — state transition strategy for critical domain lifecycles
- `architecture/extensibility.md` — provider-based extensibility strategy and constraints
- `architecture/capability-catalog-and-extensions.md` — capability catalog (capabilities/integrations/add-ons), extension model, lifecycle, tenant activation, and enablement over the provider registry (TRC-CAPABILITY-CATALOG-001)
- `architecture/feature-flags.md` — feature-flag strategy with Microsoft.FeatureManagement
- `architecture/ai-capability-strategy.md` — product AI strategy: assistant/recommendations/automation, privacy-first data boundary, human-in-the-loop, auditability, entitlement gating (TRC-AI-001)
- `architecture/generic-patterns.md` — recommended generic patterns and boundaries
- `architecture/coding-standards.md` — C# coding standards and readability rules
- `architecture/security.md` — security model, trust boundaries, and protections
- `architecture/privacy-and-compliance.md` — privacy categories and compliance readiness rules
- `architecture/data-access.md` — EF Core/PostgreSQL data-access policies
- `architecture/api-versioning.md` — API versioning and deprecation strategy
- `architecture/search-strategy.md` — PostgreSQL-first search strategy and evolution criteria
- `architecture/data-retention.md` — retention recommendations and deletion/anonymization strategy
- `architecture/reporting-and-analytics.md` — reporting and analytics model with MVP constraints
- `architecture/seo-analytics-attribution.md` — SEO, web analytics, attribution, and conversion measurement for public properties (growth; consent-gated)
- `architecture/deployment.md` — environment and deployment flow baseline
- `architecture/backup-and-recovery.md` — backup, retention, RPO/RTO, recovery guidance
- `architecture/upgrade-strategy.md` — dependency/framework upgrade process and rollback planning
- `architecture/sdlc.md` — SDLC, release, versioning, branching, and governance model
- `architecture/architecture-governance-domain-model.md` — architecture governance entities, policies, evidence model, and reporting model
- `architecture/testing-strategy.md` — canonical automation-first testing strategy and quality gates
- `architecture/integration-guidelines.md` — integration/webhook/idempotency principles
- `architecture/meta-integration-blueprint.md` — Meta integration capability (login, Pages/Instagram/Messenger, Lead Ads ingestion, tenant token storage, consent/revoke/audit) (TRC-META-INTEGRATIONS-001)
- `architecture/google-integration-blueprint.md` — Google integration capability (OAuth scopes, Calendar/Gmail/Contacts/Business Profile, tenant token storage, consent/revoke/audit) (TRC-GOOGLE-INTEGRATIONS-001)
- `architecture/ux-backend-readiness-checklist.md` — UX-to-domain capability mapping and backend readiness gate for frontend work
- `architecture/telegram-bot-runtime.md` — Telegram Bot runtime architecture: update processing, routing, localization, configuration
- `architecture/telegram-identity-binding.md` — Telegram identity binding and account linking architecture
- `architecture/telegram-miniapp-auth.md` — Telegram Mini App authentication flow
- `architecture/telegram-observability.md` — Telegram channel observability and audit rules

### Architecture — Domain Blueprints

- `architecture/domain/integration-ownership-blueprint.md` — **Integration ownership model**: platform-scoped (practitioner) vs tenant-scoped (studio); Google Calendar, Meta, provider classification table (TRC-INTEGRATIONS-OWNERSHIP-001)
- `architecture/domain/practitioner-first-blueprint.md` — **Practitioner context**: PractitionerProfile (IPlatformOwned), TrustLedger, StudioCollaboration state machine, cross-context event flow (TRC-PRACTITIONER-FIRST-001) ← **start here for Epic #452**
- `architecture/domain/practitioner-infrastructure-spec.md` — **Practitioner persistence**: two-DbContext model (PlatformDbContext vs TenantDbContext), PlatformActorId join key (no FK), append-only ledger + erasure, two-history migration scope (TRC-PRACTITIONER-INFRA-001)
- `architecture/domain/first-vertical-slice-blueprint.md` — domain-first blueprint for the M1 core operations slice (TRC-001)
- `architecture/domain/scheduling-booking-blueprint.md` — domain blueprint for scheduling and booking slice
- `architecture/domain/notification-pipeline-blueprint.md` — domain blueprint for notification pipeline
- `architecture/domain/domain-scenarios-blueprint.md` — **Domain scenarios**: 6 practitioner-first scenarios with trust event chains, Mermaid sequence diagrams, notification trigger map, and constitutional invariant validation (TRC-SCENARIOS-001)
- `architecture/domain/content-hub-blueprint.md` — **Content Hub + Learning Paths**: two new tenant-scoped contexts — ContentPage publish lifecycle (unblocks `/admin/content`), LearningPath/Enrolment progress; commands/queries/events, public-exposure rules, resolved decisions (TRC-CONTENT-HUB-001)

---

## Domain

- `domain/ubiquitous-language.md` — core domain language and term boundaries
- `domain/bounded-contexts.md` — initial bounded contexts and ownership rules
- `domain/context-map.md` — inter-context relationships and boundary contracts
- `domain/aggregates.md` — aggregate boundaries, invariants, and domain-event ownership
- `domain/commands-and-queries.md` — application command/query contracts by bounded context
- `domain/events.md` — event catalog by bounded context and contract requirements
- `domain/read-models.md` — query-side projections/view models for UX and reporting
- `domain/invariants.md` — business invariant registry with severity and error-code mapping
- `domain/workflows.md` — business workflows, lifecycle transitions, and failure paths
- `domain/policies.md` — cross-aggregate decision policies and orchestration rules
- `domain/first-vertical-slice.md` — domain model source of truth for the first implementation slice (TRC-001)
- `domain/traceability-matrix.md` — workflow-to-invariants/commands/events/tests/milestones trace links
- `domain/decision-log.md` — open/proposed/decided domain and architecture decisions tracker
- `domain/domain-glossary-status.md` — term stability map (stable/provisional/conflict-prone)

---

## Planning

- `planning/development-roadmap.md` — milestone-based development order and release outputs
- `planning/first-vertical-slice.md` — M1 slice implementation state, task hierarchy, and start order
- `planning/github-workflow.md` — GitHub milestones/issues/projects/releases operating workflow

---

## Research

- `research/solo-professional-business-model.md` — evaluation of Solo Professional / venue-rental support: market fit, Studio vs Solo workflow matrix, domain impact, and a phased roadmap recommendation (reuse the practitioner-first model) (TRC-SOLO-PROFESSIONAL-001)

---

## Product

- `product/ux-ia.md` — required public/client/admin UX structure
- `product/personas-and-workflow-journeys.md` — primary personas and cross-channel workflow journeys
- `product/information-architecture.md` — route groups, workspace navigation, role visibility, and Telegram handoff model
- `product/branding.md` — product naming and branding rules
- `product/search-discovery.md` — SEO/GEO and search discoverability baseline
- `product/mvp-scope.md` — what is included and deferred for MVP
- `product/out-of-scope.md` — explicitly excluded architecture/product scope
- `product/risks-and-assumptions.md` — product, technical, and operational risk baseline
- `product/licensing-and-monetization.md` — licensing, editions, SaaS, and monetization strategy
- `product/product-constitution.md` — public product commitments: what FlowOS will never do, financial honesty clause, positive-sum obligation, governance of the constitution itself (TRC-CONSTITUTION-001)
- `product/mission.md` — philosophical foundation: trust, intention, responsibility as design constraints; the implicit layer beneath all product decisions (TRC-MISSION-001)
- `product/trust-economy.md` — «Довіра» platform-level reputation currency: concept, formation events, bootstrap credit, and relationship to gamification and monetisation
- `product/growth-and-external-integrations.md` — growth funnel, SEO, analytics, attribution, provider integration, consent, revocation, and tenant-scoped integration blueprint
- `product/vision.md` — platform vision, teacher-first positioning, and network model
- `product/design-concept.md` — design language, palette, typography, and surface reference

---

## UI

- `ui/README.md` — **authoritative frontend documentation index** (start here): all UI docs by layer, authoritative vs superseded, links to sitemap & canon
- `ui/sitemap.md` — routable UI surface: every route with its layout, auth gate, and known issues (TRC-UI-PLAN-001)
- `ui/design-system.md` — initial UI design system direction for website and admin
- `ui/contracts/information-architecture.md` — UI shell and route guard guidance derived from product IA
- `ui/_archive/page-specifications.md` — page inventory and page behavior blueprint (routes, roles, states, data dependencies)
- `ui/component-catalog.md` — reusable UI component catalog and state contract
- `ui/contracts/authentication-authorization.md` — authentication, authorization, route guard, and tenant-context UX
- `ui/contracts/data-access-patterns.md` — UI data access, pagination, caching, mutation, and error handling patterns
- `ui/blueprints/cross-channel-experience.md` — Web and Telegram channel responsibilities, account linking, tenant context, and deep-link UX
- `ui/blueprints/telegram-experience.md` — Telegram conversational UX, commands, message templates, confirmations, notification preferences
- `ui/landing-page-blueprint.md` — public website and landing page blueprint (TRC-LANDING-001)
- `ui/blueprints/booking-flow-waitlist-availability.md` — booking, waitlist, availability, and cancellation UX (TRC-UI-BOOKING-FLOW-001)
- `ui/blueprints/scheduling-wizard-and-event-calendar-blueprint.md` — guided scheduling wizard and public event calendar UX (TRC-SCHEDULING-UX-001, TRC-EVENT-CALENDAR-001)
- `ui/blueprints/calendar-hoteling-spec.md` — admin/practitioner calendar (day/week/month) and hoteling space tiles (TRC-UI-CALENDAR-001)
- `ui/practitioner-public-page-spec.md` — `/p/{slug}` practitioner public profile & booking page behaviour and states; Tenant-Mobile archetype, public/private trust signal boundary (TRC-UI-PUBLIC-PAGE-001)
- `ui/contracts/accessibility-responsive.md` — accessibility and responsive behavior baseline
- `ui/brand-assets/pages/` — interactive HTML reference mockups for platform and tenant surfaces (feed, schedule, profile, CRM, onboarding, trust/light, new-students, content-hub, etc.); PNG thumbnails alongside each `.html`

---

## Patterns

- `patterns/tenant-patterns.md` — mandatory tenant isolation patterns
- `patterns/blazor-patterns.md` — Blazor UI composition, Radzen wrapper rules, and anti-patterns
- `patterns/event-patterns.md` — event-driven integration patterns between modules
- `patterns/efcore-patterns.md` — EF Core and PostgreSQL conventions
- `patterns/payment-patterns.md` — LiqPay and payment domain patterns
- `patterns/error-handling-localization-patterns.md` — unified error handling with mandatory Ukrainian localization
- `patterns/dotnet-generics-patterns.md` — .NET generics usage guidelines
- `patterns/development-coding-rules.md` — constants/enums and baseline coding rules

---

## Process

- `process/developer-workflow.md` — day-to-day implementation workflow with testing and quality-gate expectations
- `process/definition-of-done.md` — completion criteria
- `process/quality-gates.md` — required local and CI quality gates including testing and coverage governance
- `process/change-rules.md` — change policy and guardrails
- `process/context-routing.md` — knowledge ownership model, command/task routing, role and team context routing
- `process/bug-reporting.md` — bug report fields, triage, severity, and closure workflow
- `process/local-tooling-environment.md` — local tooling setup and environment configuration
- `process/tooling-limitations.md` — known tooling/runtime limitations and fallback behavior

### Process — AI-Assisted Engineering

- `process/ai-assisted-engineering/context-index-schema.md` — schema for AI context index documents
- `process/ai-assisted-engineering/context-index-ai-usage.md` — AI usage guidelines and context routing
- `process/ai-assisted-engineering/context-index-research.md` — research context index for AI-assisted work
- `process/ai-assisted-engineering/documentation-freshness.md` — documentation freshness policy and staleness detection

### Process — Constitution Governance

- `process/constitution-governance.md` — quorum rules for amending the Product Constitution; owner expansion policy; amendment history (TRC-CONSTITUTION-GOV-001)

### Process — Project Management

- `process/project-management/github-project-management.md` — GitHub project workflow, hierarchy, and operating model
- `process/project-management/collaboration-workflow.md` — status and ownership flow
- `process/project-management/delivery-lifecycle.md` — canonical delivery lifecycle: planning, refinement, implementation, closeout
- `process/project-management/delivery-planning.md` — delivery planning process and cadence
- `process/project-management/planning-cadence.md` — planning cadence and review rhythm
- `process/project-management/milestones-roadmap.md` — initial milestones and target dates
- `process/project-management/milestone-closure-runbook.md` — milestone closure checklist and runbook
- `process/project-management/label-taxonomy.md` — label system for type/priority/domain/severity
- `process/project-management/governance-taxonomy.md` — governance taxonomy and classification rules
- `process/project-management/governance-documentation-review.md` — governance documentation review process
- `process/project-management/issue-traceability-rules.md` — how issues/PRs must reference domain Trace IDs
- `process/project-management/issue-type-selection-guidelines.md` — when to use Epic/Feature/Task/Bug issue types
- `process/project-management/github-pr-automation.md` — PR creation, linking, and metadata sync automation rules (`flowos pr validate`, `flowos pr open`)
- `process/project-management/github-management-automation.md` — GitHub management automation overview
- `process/project-management/github-project-views.md` — GitHub Projects V2 views configuration
- `process/project-management/github-projects-governance.md` — project field governance and sync rules
- `process/project-management/project-field-taxonomy-setup.md` — project field taxonomy setup and node IDs
- `process/project-management/project-field-first-planning-policy.md` — project-field-first planning policy
- `process/project-management/project-health-dashboard.md` — project health dashboard specification
- `process/project-management/github-relations-setup.md` — GitHub native sub-issue relations setup
- `process/project-management/github-bootstrap-m0-m1.md` — M0/M1 GitHub bootstrap and seeding runbook
- `process/project-management/github-script-migration.md` — script migration from ad-hoc to CLI-first model
- `process/project-management/github-workflow-simplification-roadmap.md` — roadmap for simplifying GitHub workflow automation
- `process/project-management/github-workflow-policy-audit.md` — audit of current workflow policy compliance
- `process/project-management/pm-operating-instructions.md` — Codex/AI project management operating instructions

---

## Channels

- `channels/telegram.md` — Telegram channel architecture, runtime, identity binding, and integration boundaries

---

## Domains (extended scope)

- `domains/gamification.md` — tenant-configurable gamification, rewards, progression, challenge, anti-abuse, and analytics framework
- `domains/shop.md` — mini shop scope and boundaries

---

## Security

- `security/security-baseline.md` — minimum security and privacy controls
- `security/social-auth.md` — social registration/login, account linking, and auth safety rules
- `security/audit-system.md` — mandatory audit system scope, integrity, access, and compliance rules
- `security/owasp-review-m4.md` — OWASP top-10 review scoped to M4

---


## Operations

- `operations/observability-audit.md` — logs, telemetry, and audit rules
- `operations/health-checks.md` — liveness/readiness/deep checks and degradation policy
- `operations/telegram-setup.md` — Telegram bot registration, per-stage tokens, webhook vs polling, per-studio tenancy model (DECIDED)
- `operations/liqpay-setup.md` — LiqPay registration, sandbox/live keys per stage, callback verification, tenancy model (OPEN)
- `operations/google-integrations-setup.md` — Google OAuth/Calendar credential setup, scopes, per-stage redirect URIs; see `architecture/google-integration-blueprint.md` for the architecture
- `operations/meta-integrations-setup.md` — Meta (Facebook/Instagram) app setup, Tier 1 vs Tier 2 scope decision; see `architecture/meta-integration-blueprint.md` for the architecture
- `operations/seo-geo-discovery-guide.md` — tactical SEO/GEO-AI/Local implementation guide: priority order, structured data, NAP, GBP onboarding; see `architecture/seo-analytics-attribution.md` for strategy

---

## Architecture Decision Records (ADR)

- `adr/README.md` — ADR index and format guide
- `adr/0001-adopt-modular-monolith.md` — decision to use modular monolith over microservices
- `adr/0002-use-shared-postgresql-with-tenantid-isolation.md` — shared PostgreSQL with TenantId row-level isolation
- `adr/0003-use-wolverine-for-application-messaging.md` — Wolverine as mediator and messaging backbone
- `adr/0004-define-module-boundary-and-contract-model.md` — module boundary and cross-module contract model
- `adr/0005-telegram-channel-adapter-architecture.md` — Telegram channel adapter architecture decision
- `adr/0006-scenario-and-blueprint-visualization-strategy.md` — two-level visualization strategy: Structurizr DSL for C4 architecture diagrams, Mermaid for scenario and workflow diagrams in blueprints

---

## AI

Canonical agent rules live in `AGENTS.md` (imported by `CLAUDE.md`). Specialized agents are Claude Code subagents in `.claude/agents/`.

- `../AGENTS.md` — canonical operating rules for all agents
- `../CLAUDE.md` — Claude Code entry point (imports `AGENTS.md` + subagents/skills/MCP)
- `../.claude/agents/` — FlowOS subagents (architecture-reviewer, domain-designer, issue-planner, testing-reviewer, pr-author, pr-reviewer)
- `ai/pull-request-guidelines.md` — AI-assisted PR authoring guidelines
- `ai/prompts/practitioner-first-design-context.md` — reusable design-context prompt for UI work

---

## Reports

- `reports/current-iteration.md` — current iteration status snapshot
- `reports/project-health.md` — project health dashboard snapshot
- `reports/release-readiness.md` — release readiness checklist snapshot
- `reports/m0-refinement.md` — M0 milestone refinement report
- `reports/m1-refinement.md` — M1 milestone refinement report
