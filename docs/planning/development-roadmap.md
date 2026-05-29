# FlowOS Development Roadmap

## Purpose

This roadmap defines recommended development order using GitHub Milestones, Issues, Projects, and Releases.

FlowOS delivery is organized by vertical slices and business capabilities, not technical layers.

## Milestones Overview

- M0 Foundation
- M1 Core Domain Slice
- M2 Memberships
- M3 Payments
- M4 CRM
- M5 Website
- M6 Multi-Tenancy / SaaS Readiness
- M7 Automation
- M8 Commerce / Mini Shop
- M9 Gamification
- M10 Mobile / PWA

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

## M1 Core Domain Slice

### Goal
Deliver first real business slice end-to-end.

### Scope
Tenant -> Client -> Class/Schedule -> Booking -> Attendance -> Notification

### Main epics
- Core Scheduling and Booking Slice
- Notifications/Reminders Baseline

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

## M2 Memberships

### Goal
Add memberships lifecycle and visit usage logic.

### Scope
- membership plans
- activation/freeze/expiration
- visit consumption and constraints

### Main epics
- Membership Lifecycle
- Membership and Booking Integration

### Example GitHub issues
- Add membership aggregate and invariants
- Integrate membership validation in booking flow
- Add expiration reminder jobs

### Acceptance criteria
- membership rules enforced in booking/attendance
- clear error semantics and localization
- tenant-aware membership queries tested

### Release output
- `v0.3.0-memberships`

---

## M3 Payments

### Goal
Deliver production-safe payments baseline with LiqPay.

### Scope
- checkout creation
- callback/webhook validation
- reconciliation
- failure/cancel/refund states
- internal credits separation rule

### Main epics
- LiqPay Integration
- Payment Reliability and Audit

### Example GitHub issues
- Implement LiqPay checkout command and state model
- Implement callback signature validation
- Implement reconciliation job and idempotency checks
- Add payment audit trail and failure scenarios

### Acceptance criteria
- payment status transitions auditable
- callback security validated
- retry/reconciliation behavior tested

### Release output
- `v0.4.0-payments`

---

## M4 CRM

### Goal
Establish CRM baseline for lead/client operations.

### Scope
- lead capture
- client profile and segmentation baseline
- interaction notes/activity timeline baseline

### Main epics
- Lead and Client Management
- CRM Search and Filtering

### Example GitHub issues
- Create lead intake workflow
- Build client profile and status model
- Add CRM list/search views with tenant scoping

### Acceptance criteria
- CRM flows are tenant-safe
- search/filter use cases are functional
- audit for key CRM state changes exists

### Release output
- `v0.5.0-crm`

---

## M5 Website

### Goal
Deliver branded public website with booking entry points.

### Scope
- landing/about/classes/schedule/instructors/prices/contact/faq
- gallery (photo/video)
- SEO/GEO baseline
- responsive + light/dark theme

### Main epics
- Public Website Experience
- SEO/GEO Discoverability

### Example GitHub issues
- Implement public page IA and routing
- Add structured metadata/sitemap/robots/canonical baseline
- Add gallery management integration in admin

### Acceptance criteria
- public pages complete and branded
- SEO/GEO baseline implemented
- responsive behavior and theme support validated

### Release output
- `v0.6.0-website`

---

## M6 Multi-Tenancy / SaaS Readiness

### Goal
Harden tenant model for multi-studio growth.

### Scope
- tenant settings boundaries
- role/permission hardening
- feature flag readiness
- cross-tenant safety and support operations

### Main epics
- Tenant Governance and Isolation Hardening
- SaaS Plan Readiness

### Example GitHub issues
- Review and harden all critical tenant-scoped queries
- Add tenant-level feature configuration model
- Add support/admin safeguards for elevated operations

### Acceptance criteria
- no critical cross-tenant leakage paths
- role boundaries validated
- tenant-level configuration patterns stable

### Release output
- `v0.7.0-saas-readiness`

---

## M7 Automation

### Goal
Scale operational workflows and engagement automation.

### Scope
- Hangfire reliability maturity
- n8n orchestration workflows
- advanced reminders and communication cadence

### Main epics
- Internal Job Reliability
- External Workflow Automation

### Example GitHub issues
- Implement queue strategy for Hangfire jobs
- Add n8n workflow set for lead routing and alerts
- Add retry/alert policy for failed workflow executions

### Acceptance criteria
- automation flows observable and reliable
- no core invariants depend solely on n8n

### Release output
- `v0.8.0-automation`

---

## M8 Commerce / Mini Shop

### Goal
Deliver mini-shop baseline integrated with core flows.

### Scope
- product catalog
- cart/order
- LiqPay checkout for orders
- optional internal credits payment path

### Main epics
- Shop Core
- Order and Payment Integration

### Example GitHub issues
- Implement product/category/variant baseline
- Add cart and order creation flow
- Integrate order payment and status propagation

### Acceptance criteria
- end-to-end order flow works
- payment and order states are auditable
- tenant boundaries preserved

### Release output
- `v0.9.0-shop`

---

## M9 Gamification

### Goal
Enable engagement loops through event-driven gamification.

### Scope
- achievements/rewards/challenges baseline
- points/credits transaction logic
- streak and loyalty rules

### Main epics
- Achievement Engine
- Rewards and Loyalty

### Example GitHub issues
- Add achievement unlock handlers from attendance/booking events
- Add reward issuance flow with audit
- Add streak calculation baseline

### Acceptance criteria
- gamification remains event-driven
- no direct coupling inside booking core logic
- reward state and credits changes audited

### Release output
- `v0.10.0-gamification`

---

## M10 Mobile / PWA

### Goal
Prepare and deliver mobile-ready experience.

### Scope
- PWA enablement baseline
- API hardening for mobile clients
- notification/deep-link readiness

### Main epics
- PWA Readiness
- Mobile API Experience

### Example GitHub issues
- Add PWA manifest/service worker baseline
- Review token/refresh and session flows for mobile
- Implement deep-link routing strategy

### Acceptance criteria
- core user journeys usable on mobile/PWA
- APIs and auth model are mobile-safe

### Release output
- `v1.0.0-mobile-pwa`

---

