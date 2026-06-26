# Backend Capability Architecture for UX, Channels, and Product Extensions

Trace ID: TRC-BACKEND-CAPABILITY-001
Trace Scope: TRC-BACKEND-CAPABILITY-001, TRC-UX-BACKEND-001, TRC-CHANNELS-BACKEND-001
Related: #370, #321, #329, #371, #372, #373, #435, #437, #444

## Purpose

Define the backend capability control plane for FlowOS product expansion across Web UI, Telegram, PWA, public booking, growth, gamification, loyalty, content, analytics, and external integrations.

This document does not replace the domain blueprints, module boundary rules, or product/UI specifications. It routes every new user-facing capability to the canonical source that owns its domain mapping, application contracts, read models, public exposure rules, and follow-up implementation work.

## Core Rule

Every non-trivial UX, channel, growth, integration, analytics, or product-extension feature must pass through the backend readiness sequence before implementation:

1. Ubiquitous language.
2. Bounded context.
3. Business workflow.
4. Aggregate root and invariants.
5. Domain events.
6. Commands and queries.
7. Typed errors.
8. Tenant rules.
9. Read models and projections.
10. Public or channel exposure boundary.
11. Persistence impact.
12. Test focus.

The canonical mapping format and readiness checklist live in `docs/architecture/ux-backend-readiness-checklist.md`.

## Architecture Boundaries

| Rule | Implication |
|---|---|
| Web, Telegram, PWA, and public pages are channels, not domain owners. | They call application commands/queries and render read models. They do not enforce aggregate invariants. |
| External providers are adapters, not domain owners. | Provider schemas, credentials, and webhooks stay inside Integrations/Infrastructure boundaries. |
| Read models are optimized contracts, not aggregate exports. | UI and analytics projections expose only fields needed by the workflow and remain tenant-scoped unless explicitly global. |
| Domain events are facts, not localized messages. | Notifications, analytics, and channel adapters translate facts into presentation or projections downstream. |
| Public exposure is explicit. | Unauthenticated endpoints must resolve tenant by slug/host and must never accept raw `TenantId` from public clients. |
| Platform analytics and tenant analytics are separate scopes. | Platform roles can see SaaS/global aggregates; studio roles see only tenant-owned metrics. |

## Capability Coverage Matrix

| Capability | Canonical source | Owner contexts | Cross-channel contracts | Public exposure | Current status | Follow-up |
|---|---|---|---|---|---|---|
| UX-to-domain readiness gate | `docs/architecture/ux-backend-readiness-checklist.md` | Architecture, Product, all feature owners | Mapping template; backend readiness checklist | N/A | Covered by #371 | Apply checklist to all new UX/channel issues. |
| Scheduling, booking, availability, waitlist, event calendar | `docs/architecture/domain/scheduling-booking-blueprint.md`, `docs/ui/blueprints/booking-flow-waitlist-availability.md` | Scheduling, Booking, Attendance, Memberships, Notifications | `CreateBookingCommand`, `CancelBookingCommand`, `JoinWaitlistCommand`, `LeaveWaitlistCommand`, `GetAvailableSlotsQuery`, `GetCalendarProjectionQuery`, `GetClassAvailabilityQuery`, `GetClientBookingsQuery`, `GetWaitlistPositionQuery` | Public read-only availability/calendar; authenticated booking mutation | Blueprint and M1 code coverage in place via #372, #435, #437, #444 | UI consumption continues through #426, #427, #441. Admin slot waitlist queue read model may need a dedicated query. |
| Notification event pipeline and delivery orchestration | `docs/architecture/domain/notification-pipeline-blueprint.md`, `docs/architecture/notification-architecture.md` | Notifications, Integrations | `SetNotificationPreferenceCommand`, `GetNotificationCenterQuery`, `GetDeliveryAuditQuery`, event subscriptions | Authenticated notification center and admin/support audit views | Blueprint covered by #373; runtime implementation should be verified per slice | Add notification preferences UI and verify preference command/API coverage before client settings implementation. |
| Telegram and future channel adapters | `docs/architecture/telegram-bot-runtime.md`, `docs/architecture/telegram-identity-binding.md`, `docs/architecture/telegram-miniapp-auth.md`, `docs/ui/blueprints/cross-channel-experience.md`, `docs/ui/blueprints/telegram-experience.md` | Telegram adapter, Identity & Access, Notifications, target application contexts | Same application commands/queries as Web; channel-specific identity binding | No direct tenant data until identity binding and authorization complete | Architecture covered for Telegram; PWA/mobile remain future channel variants | Any new channel issue must prove command/query reuse and tenant-context handoff. |
| Public website, public booking, discovery, SEO/GEO | `docs/product/growth-and-external-integrations.md`, `docs/ui/landing-page-blueprint.md`, `docs/product/search-discovery.md`, `docs/architecture/domain/scheduling-booking-blueprint.md` | Website/Public Experience, CRM, Scheduling, Booking, Integrations, Analytics | `SubmitPublicLead`, `StartPublicBookingFlow`, public schedule/class/pricing queries | Public read-only content and tenant-scoped booking discovery | Public booking exposure covered by #437; growth epic #329 closed | Public conversion event contracts and tenant public content backend may need dedicated feature issues before CMS/analytics work. |
| External integrations and provider ownership | `docs/architecture/domain/integration-ownership-blueprint.md`, `docs/product/growth-and-external-integrations.md`, `docs/architecture/integration-guidelines.md` | Integrations, CRM, Notifications, Scheduling, Analytics | Provider capability contracts; webhook normalization; tenant integration status queries | Provider callbacks only through signed/validated adapter endpoints | Integration ownership blueprint exists; provider registry code exists for current scope | Add feature issues per provider capability instead of broad provider implementation tasks. |
| Gamification, loyalty, rewards, progression | `docs/domains/gamification.md`, `docs/domain/events.md`, `docs/domain/read-models.md` | Gamification, Attendance, Booking, Memberships, Payments, Shop, Notifications | Achievement/reward/challenge commands and client/admin read models are defined at framework level, not implementation level | Authenticated client/admin only by default; public leaderboards require explicit privacy design | Product/domain framework exists; implementation slices remain open/future | Derive feature issues for gamification aggregates, point ledger, rewards, achievements, leaderboards, and tenant analytics read models. |
| Content hub and learning paths | `architecture/domain/content-hub-blueprint.md` (TRC-CONTENT-HUB-001, #589) | Content Hub (ContentPage); Learning Paths (LearningPath, Enrolment) — both new tenant-scoped contexts | Content: Create/Update/Publish + `GetTenantContentPagesQuery`/`GetPublishedPageBySlugQuery`. Paths: author/enrol/progress commands + admin/public/student read models | Public read-only published content; client progress authenticated/student-scoped | Blueprint defined (#589); implementation slices derived | Blueprint resolved the gap; derive implementation Tasks (first: Content Hub admin list read model unblocking `/admin/content`). |
| Analytics, reporting, dashboards, projections | `docs/architecture/reporting-and-analytics.md`, `docs/domain/read-models.md`, `docs/domain/commands-and-queries.md`, `docs/product/growth-and-external-integrations.md` | Analytics plus source modules producing events | `RefreshAnalyticsSnapshot`, `RebuildMetricWindow`, `GetTenantDashboard`, `GetBookingMetrics`, `GetRevenueMetrics`, `GetRetentionMetrics` | Tenant dashboards authenticated; platform dashboards global-role restricted | Baseline architecture exists; detailed projection ownership and implementation slices remain open | Create feature issues for analytics projection architecture, tenant dashboard read models, conversion attribution, and platform usage analytics. |
| Read model/dashboard projection architecture | `docs/domain/read-models.md`, `docs/architecture/reporting-and-analytics.md`, module blueprints | Source context owns source facts; Analytics owns KPI aggregation | Query-side projections and event-fed aggregates | Scope depends on read model; tenant-scoped by default | Baseline exists | Add per-surface projection tasks when UI asks for cross-aggregate views. |

## Backend Readiness Decision Table

| Readiness state | Meaning | Allowed next step |
|---|---|---|
| `Mapped` | Capability has bounded context, workflow, aggregate, events, commands/queries, typed errors, tenant rules, read models, persistence impact, and tests documented. | Create implementation feature/task issues. |
| `Blueprint only` | Capability has architecture/domain design but no verified implementation tasks. | Audit gaps and create scoped feature issues. |
| `Implemented slice` | Capability has code, tests, and docs for the stated slice. | Build UI/channel adapters against application contracts. |
| `Gap` | Capability appears in product/epic scope but lacks a canonical backend blueprint. | Create a blueprint feature issue before implementation. |

## Follow-Up Issue Derivation Rules

When deriving Feature or Task issues from this epic:

- Use the issue template fields exactly, including trace scope, invariants, events, command/query scope, tenant impact, and test plan.
- Link the issue to the canonical source document from the coverage matrix.
- Close only the child implementation issue unless every child needed by #370 is complete.
- For channel/UI tasks, state the backend readiness evidence and the application contracts consumed.
- For public surfaces, state unauthenticated boundaries, tenant resolution strategy, rate limiting expectations, and what private data remains inaccessible.
- For analytics/read models, state the source event/query contracts, projection freshness expectations, tenant scope, and platform/global role boundaries.
- For integrations, state provider capability, scopes, credential storage boundary, webhook validation, idempotency, and disconnect/revocation behavior.

## Current Gaps

| Gap | Why it matters | Recommended issue type |
|---|---|---|
| Analytics projection architecture details | Existing docs define principles and candidate queries, but not event-to-projection ownership, freshness, rebuild, and dashboard slice contracts. | Feature: define analytics and dashboard projection backend blueprint. |
| Gamification implementation decomposition | The framework exists, but implementation issues must be sliced by aggregates and policies before code starts. | Feature/task set under gamification milestone. |
| Notification preferences UI/backend verification | Blueprint references preferences; implementation readiness should be verified before UI task creation. | Task: audit notification preference command/query/API coverage and create missing implementation tasks. |
| Tenant public content backend | Public website UX exists, but tenant-managed content publishing and public content read contracts need a backend blueprint before CMS-like work. | Feature: define tenant public content backend capability. |

## Acceptance Criteria Mapping

| #370 criterion | Evidence |
|---|---|
| Backend capability mapping is documented for new UX/Growth features. | `docs/architecture/ux-backend-readiness-checklist.md` plus this coverage matrix. |
| Each product area identifies bounded context, workflow, aggregate, events, commands, queries, typed errors, tenant rules, persistence impact, and tests. | Covered for readiness gate, scheduling/booking, notifications, integrations, gamification framework; gaps are explicitly listed for content and analytics details. |
| UI/channel behavior is separated from domain/application logic. | Architecture boundaries and channel adapter rules in this document, module boundaries, Telegram docs, and UI docs. |
| Cross-channel commands and queries are documented. | Coverage matrix links Web/Telegram/public surfaces to application contracts and canonical command/query docs. |
| Event-driven integration points are documented. | Notification blueprint, eventing architecture, domain events catalog, gamification framework, and integration ownership blueprint. |
| Read model and projection needs are documented. | `docs/domain/read-models.md`, scheduling/booking blueprint, notification blueprint, reporting/analytics doc, and this gap matrix. |
| Tenant isolation and public exposure rules are documented. | Tenant rules in this document, UX readiness checklist, scheduling public exposure, integration rules, and reporting/analytics scope rules. |
| Follow-up Feature and Task issues can be derived. | Follow-up derivation rules and current gaps table. |

## References

- `docs/architecture/ux-backend-readiness-checklist.md`
- `docs/architecture/domain/scheduling-booking-blueprint.md`
- `docs/architecture/domain/notification-pipeline-blueprint.md`
- `docs/architecture/domain/integration-ownership-blueprint.md`
- `docs/architecture/reporting-and-analytics.md`
- `docs/domain/read-models.md`
- `docs/domain/commands-and-queries.md`
- `docs/domains/gamification.md`
- `docs/product/growth-and-external-integrations.md`
- `docs/ui/blueprints/cross-channel-experience.md`
- `docs/ui/blueprints/telegram-experience.md`
