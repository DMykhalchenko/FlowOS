# Domain Glossary Status

Trace ID: TRC-DOMAIN-GLOSSARY-001

## Purpose

Track maturity and stability of FlowOS domain terminology.

This document complements `ubiquitous-language.md` and highlights terms that still need product/architecture alignment.

## Status Levels

- `Stable`: agreed and safe for implementation.
- `Provisional`: mostly agreed, minor refinements pending.
- `Conflict-Prone`: unresolved ambiguity with potential architecture impact.

## Fields

- Term
- Status
- Owner
- Related Contexts
- Current Definition Snapshot
- Open Risk
- Next Action

---

## Stable Terms

### Tenant
- Status: Stable
- Owner: Platform / Tenancy
- Related Contexts: Platform, Identity, all tenant-owned modules
- Current Definition Snapshot: isolation boundary for business data and operations
- Open Risk: low
- Next Action: enforce in all contracts/tests

### User
- Status: Stable
- Owner: Identity & Access
- Related Contexts: Identity, Authorization
- Current Definition Snapshot: authenticated identity principal
- Open Risk: low
- Next Action: maintain role-scope clarity

### Client
- Status: Stable
- Owner: CRM
- Related Contexts: CRM, Booking, Memberships, Commerce
- Current Definition Snapshot: studio customer profile
- Open Risk: low
- Next Action: preserve User vs Client separation

### Booking
- Status: Stable
- Owner: Booking
- Related Contexts: Booking, Scheduling, Attendance
- Current Definition Snapshot: reservation for schedule slot
- Open Risk: medium (capacity edge cases)
- Next Action: finalize capacity authority decision

### Attendance
- Status: Stable
- Owner: Attendance
- Related Contexts: Attendance, Memberships, Gamification
- Current Definition Snapshot: actual participation outcome
- Open Risk: medium (no-show policy variants)
- Next Action: finalize no-show penalty defaults

### Membership
- Status: Stable
- Owner: Memberships
- Related Contexts: Memberships, Booking, Payments
- Current Definition Snapshot: entitlement lifecycle and usage rules
- Open Risk: medium (freeze/refund coupling)
- Next Action: resolve DEC-003

### Payment
- Status: Stable
- Owner: Payments
- Related Contexts: Payments, Memberships, Commerce
- Current Definition Snapshot: financial transaction state machine
- Open Risk: medium (out-of-order webhook handling)
- Next Action: eventing/outbox ADR

### Order
- Status: Stable
- Owner: Commerce
- Related Contexts: Commerce, Payments
- Current Definition Snapshot: commerce purchase aggregate
- Open Risk: low
- Next Action: maintain separation from payment ownership

### Notification
- Status: Stable
- Owner: Notifications
- Related Contexts: Notifications, CRM, Booking, Memberships
- Current Definition Snapshot: communication intent + delivery tracking
- Open Risk: medium (dedupe + quiet-hours defaults)
- Next Action: resolve DEC-005

---

## Provisional Terms

### Studio
- Status: Provisional
- Owner: Platform / Product
- Related Contexts: Platform, CRM, Website
- Current Definition Snapshot: business operating within tenant
- Open Risk: medium (future multi-brand / franchise implications)
- Next Action: define franchise roadmap boundary in product docs

### Leased space («приміщення»)
- Status: Provisional
- Owner: Leasing
- Related Contexts: Leasing, Scheduling, Practitioner
- Current Definition Snapshot: the thing a `HostLease` grants — one hall or the whole venue — named «приміщення» in every Ukrainian string of the lease flow (owner ruling 2026-10-02, #6843). «Зал» stays only where it means a hall of a studio as a place with its own name (`Hall`, `HallId`); identifiers are not renamed.
- Open Risk: low (the feed sub-view, ratified in #6296 as «Оренда залів», is renamed «Оренда приміщень» by #6857 on the strength of the 2026-10-02 flow-wide ruling — #6857 states that ruling covers the sub-view; confirm with the owner if it was meant narrower)
- Next Action: none — the lease-flow wording pass landed in #6857

### Class
- Status: Provisional
- Owner: Scheduling
- Related Contexts: Scheduling, Booking
- Current Definition Snapshot: session intent linked to slot
- Open Risk: medium (overlap with Schedule Slot semantics)
- Next Action: formalize in state machine + aggregate refinement

### Visit Package
- Status: Provisional
- Owner: Memberships
- Related Contexts: Memberships, Commerce
- Current Definition Snapshot: prepaid visit bundle
- Open Risk: medium (product vs entitlement packaging overlap)
- Next Action: decision on Commerce coupling model

### Invoice
- Status: Provisional
- Owner: Payments
- Related Contexts: Payments, Commerce
- Current Definition Snapshot: billable financial document
- Open Risk: medium (scope for MVP unclear)
- Next Action: define MVP invoice responsibilities explicitly

### Campaign
- Status: Provisional
- Owner: Notifications / Automation
- Related Contexts: Notifications, Automation, CRM
- Current Definition Snapshot: grouped communication sequence
- Open Risk: medium (ownership split across modules)
- Next Action: define campaign ownership policy

### Automation Workflow
- Status: Provisional
- Owner: Automation
- Related Contexts: Automation, Integrations, Notifications
- Current Definition Snapshot: orchestrated workflow execution
- Open Risk: high (boundary with n8n)
- Next Action: ADR on internal vs external workflow ownership

---

## Conflict-Prone Terms

### Reward vs InternalCredit
- Status: Conflict-Prone
- Owner: Gamification + Payments + Product
- Related Contexts: Gamification, Payments, Commerce
- Current Definition Snapshot: reward benefit may include internal value
- Open Risk: high (accounting and entitlement confusion)
- Next Action: finalize credits policy and accounting semantics (DEC-010)

### Platform Billing vs Studio Client Payment
- Status: Conflict-Prone
- Owner: Payments + Product
- Related Contexts: Payments, Platform / Tenancy
- Current Definition Snapshot: separate financial domains
- Open Risk: high (implementation coupling pressure)
- Next Action: enforce strict contract separation in event and command catalogs

### Message vs Notification
- Status: Conflict-Prone
- Owner: Notifications
- Related Contexts: Notifications, Integrations
- Current Definition Snapshot: notification intent vs channel payload artifact
- Open Risk: medium (terminology drift in implementation)
- Next Action: add explicit model naming rule in module contracts

### Gift Certificate Value Model
- Status: Conflict-Prone
- Owner: Commerce + Payments
- Related Contexts: Commerce, Payments
- Current Definition Snapshot: prepaid redeemable instrument
- Open Risk: high (single-use vs partial balance semantics)
- Next Action: resolve DEC-004 before implementation

---

## Glossary Governance

- Review glossary status during weekly triage.
- Any `Conflict-Prone` term affecting active milestone must be escalated.
- Once a term is decided, update:
  - `ubiquitous-language.md`
  - impacted domain/architecture docs
  - decision log (`decision-log.md`)
- Architecture-impacting terminology decisions should map to ADR where applicable.
