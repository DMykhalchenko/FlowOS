# FlowOS Development Roadmap

## Purpose

This roadmap defines recommended development order using GitHub Milestones, Issues, Projects, and Releases.

FlowOS delivery is organized by vertical slices and business capabilities, not technical layers.

## Milestones Overview

- M0 Foundation & Pre-MVP Setup
- M1 Core Operations MVP
- M2 Payments & Memberships
- M3 Engagement, Shop, Analytics
- M4 SaaS Hardening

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

## M1 Core Domain Slice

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
Add memberships lifecycle and visit usage logic.

### Scope
- membership plans
- activation/freeze/expiration
- visit consumption and constraints

### Main epics
- Membership Lifecycle
- Membership and Booking Integration
- LiqPay Integration

### Example GitHub issues
- Add membership aggregate and invariants
- Integrate membership validation in booking flow
- Add expiration reminder jobs

### Acceptance criteria
- membership rules enforced in booking/attendance
- clear error semantics and localization
- tenant-aware membership queries tested

### Release output
- `v0.3.0-payments-memberships`

---

## M3 Engagement, Shop, Analytics

### Goal
Deliver engagement and commerce expansion after core payments/memberships baseline.

### Scope
- mini shop baseline
- CRM/engagement and analytics progression
- event-driven gamification baseline

### Main epics
- Shop Core
- Engagement and Analytics Baseline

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
- Create lead intake workflow
- Build client profile and status model
- Add CRM list/search views with tenant scoping

### Acceptance criteria
- CRM flows are tenant-safe
- search/filter use cases are functional
- audit for key CRM state changes exists

### Release output
- `v0.5.0-saas-hardening`
## Next Milestones

Detailed planning for milestones after `M4` is tracked in:
- `docs/process/project-management/milestones-roadmap.md`
- `docs/process/project-management/github-bootstrap-m0-m1.md`
