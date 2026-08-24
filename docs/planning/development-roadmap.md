# FlowOS Development Roadmap

Trace ID: TRC-ROADMAP-001


## Purpose

This roadmap defines recommended development order using GitHub Milestones, Issues, Projects, and Releases.

FlowOS delivery is organized by vertical slices and business capabilities, not technical layers.

## Milestones Overview

- M0 - Foundation & Pre-MVP Setup
- M1 Core Operations MVP
- M2 Payments & Memberships
- M3 Engagement, Shop, Analytics
- M4 SaaS Hardening
- M5 Practitioner Platform — practitioner-first brand/identity surfaces (Media, ContentHub v2, public page); separate track from the trust-hardening milestones M6–M9 (see `docs/product/trust-hardening-milestones.md`).
- M6 Довіра Foundation — trust-economy foundation (trust-hardening track).
- M7 Acts & Proof of Participation — trust-hardening track.
- M8 Open Core & Legal Contour — trust-hardening track.
- M9 Governance Transfer — trust-hardening track.

> This list is the planning intent, not live state — milestones are added/closed over time. Resolve the current set with `gh api 'repos/:owner/:repo/milestones?state=all'` or `flowos preplan`.

---

## M0 Foundation

### Goal
Establish architecture, standards, and delivery tooling baseline.

### Scope
- modular monolith skeleton
- tenant-aware foundations (`TenantId`, scoped query patterns)
- auth baseline (Identity + OpenIddict + social auth capability)
- GitHub workflow/templates/labels/milestones/project board
- observability + health checks baseline

### Main epics
- Platform Foundation
- Auth and Security Baseline
- Delivery and Quality Baseline

Canonical GitHub issues:
- Epics: `#14`, `#15`, `#16`
- Features/Tasks: `#19`, `#20`, `#21`, `#22`

### Example GitHub issues
- Create solution and module skeleton according to architecture
- Implement tenant context abstraction and query scoping policy
- Configure OpenIddict baseline with local + social auth placeholders
- Add structured logging and health endpoints (`live/ready/deep`)

### Acceptance criteria
- architecture and process docs approved
- tenant boundaries and module boundaries enforceable
- CI/test conventions active

### Release output
- `v0.1.0-foundation`

---

## M1 Core Operations MVP

### Goal
Deliver first real business slice end-to-end.

### Scope
Tenant -> Client -> Class/Schedule -> Booking -> Attendance -> Notification

### Main epics
- Core Scheduling and Booking Slice
- Notifications/Reminders Baseline

Canonical GitHub issues:
- Epics: `#17`, `#18`
- Features: `#23`, `#24`, `#25`, `#26`

### Example GitHub issues
- Define booking aggregate and command/query flow
- Implement attendance marking and event publication
- Implement reminder trigger workflow
- Build initial Blazor flow for schedule and booking

### Acceptance criteria
- first slice works end-to-end
- tenant isolation validated
- domain events and CQRS flow validated
- localized errors (`uk-UA`) validated
- tests cover critical flow

### Release output
- `v0.2.0-core-slice`

---

## M2 Payments & Memberships

### Goal
Deliver production-safe memberships and payments baseline.

### Scope
- memberships lifecycle
- LiqPay checkout/callback/reconciliation
- payment audit and failure handling
- internal credits baseline

### Main epics
- Membership Lifecycle
- Membership and Booking Integration
- LiqPay Integration

### Example GitHub issues
- Add membership aggregate and invariants
- Integrate membership validation in booking flow
- Implement LiqPay callback signature validation
- Add payment reconciliation and idempotency checks

### Acceptance criteria
- membership rules enforced in booking/attendance
- payment status transitions are auditable
- callback security and reconciliation behavior validated

### Release output
- `v0.3.0-payments-memberships`

---

## M3 Engagement, Shop, Analytics

### Goal
Deliver engagement, commerce, and analytics expansion.

### Scope
- gamification baseline
- mini shop baseline
- analytics dashboards v1
- SEO/GEO public site readiness

### Main epics
- Shop Core
- Engagement and Analytics Baseline
- Gamification Baseline

### Example GitHub issues
- Implement product/category/variant baseline
- Add cart/order flow with tenant isolation
- Add achievement unlock handlers from booking/attendance events
- Add analytics dashboard baseline and KPI definitions

### Acceptance criteria
- end-to-end shop flow is functional
- gamification remains event-driven and auditable
- analytics baseline provides actionable operational KPIs

### Release output
- `v0.4.0-engagement-shop-analytics`

---

## M4 SaaS Hardening

### Goal
Harden tenant model and operational readiness for multi-studio growth.

### Scope
- tenant settings boundaries
- role/permission hardening
- feature flag readiness
- cross-tenant safety and support operations

### Main epics
- Tenant Governance and Isolation Hardening
- SaaS Plan Readiness

### Example GitHub issues
- Harden tenant-admin privileged operations
- Add GDPR operational playbook checks
- Expand observability/audit coverage for critical paths

### Acceptance criteria
- no critical cross-tenant leakage paths
- security/GDPR operational readiness is verified
- reliability and observability SLO baseline is established

### Release output
- `v0.5.0-saas-hardening`

---

## Telegram Channel Track

Telegram Bot and Telegram Mini App are client-channel adapters, not a separate business subsystem. They call FlowOS application-layer commands/queries; domain logic remains in FlowOS modules.

Epic: `#154` — Telegram Channel Integration

### M0 — Telegram Foundation (organizational and architecture)

Canonical GitHub issues: `#153`, `#155`

Scope:
- GitHub organizational model: Epic #154, `domain:telegram` label family, issue naming conventions
- Architecture ADR for Telegram Bot adapter and Mini App boundaries
- Tenant isolation requirements and security review expectations
- Deployment topology decision (webhook vs. long-polling)
- Configuration and secrets strategy
- Observability and health check expectations

### M1 — Core Operations Bot / Mini App MVP

Canonical GitHub issues: `#156`, `#157`, `#158`, `#159`

Scope (plan, not yet implemented):
- `/start` onboarding and tenant/studio selection
- Telegram identity binding (tenant-aware)
- Client schedule view in Mini App
- Booking creation and cancellation
- Upcoming bookings and basic reminders

### M2 — Payments & Memberships

Scope (plan):
- Membership status view
- LiqPay payment link generation
- Payment callback handling (via backend, not Telegram callbacks)
- Idempotency and signature validation

### M3 — Engagement, Shop, Analytics

Scope (plan):
- Achievement and progress notifications
- Shop/catalog view
- Tenant-isolated product browsing

### M4 — SaaS Hardening

Scope (plan):
- Role/permission hardening for Telegram handlers
- GDPR deletion/export support
- Rate limits and abuse protection
- Privileged operation audit logging

---

## Next Milestones

Milestones drift — never hardcode or assume which milestone is active or how many exist. Always resolve the live set via `gh api 'repos/:owner/:repo/milestones?state=all'` or `flowos preplan` (see AGENTS.md "Current Roadmap"). The historical M0–M4 planning docs that used to live here were archived at `_archive/general/milestones-roadmap.md` and `_archive/general/github-bootstrap-m0-m1.md`, and deleted with the rest of `_archive/` in #4348 — recoverable via `git log`, not a live path.
