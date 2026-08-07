# Reporting and Business Intelligence Experience

Trace IDs: TRC-BI-001
Related: #347

## Purpose

Define the studio-facing reporting/BI experience: dashboards, business KPIs, trends, the standard reports, exports, scheduled reports, and role-based visibility. The reporting model, required metrics, MVP constraint, and tenant scoping are authoritative in `docs/architecture/reporting-and-analytics.md`; this document specifies the UX over them.

## Reporting Scopes (don't conflate)

| Scope | Audience | Owner |
|---|---|---|
| **Studio business** reporting (bookings, attendance, revenue, clients) | StudioOwner/Admin | this doc + `reporting-and-analytics.md` |
| **Platform revenue/subscription** metrics (MRR, churn) | Platform staff | `docs/ui/blueprints/billing-subscription-ux.md`, `platform-admin-console-ux.md` |
| **Growth/marketing** analytics (traffic, funnels, attribution) | growth | `docs/architecture/seo-analytics-attribution.md` |

This document covers the first; the others are referenced for boundary clarity.

## Dashboards & KPIs

- A studio dashboard surfaces headline KPIs (upcoming/booked sessions, attendance rate, active members, period revenue) with period selection and a clear "as of" timestamp.
- KPIs show value + trend vs the previous period; figures reconcile from server state (no client-side aggregation of money).

## Standard Reports

- **Bookings** — volume, sources, cancellations/no-shows over time.
- **Attendance** — present/absent/late, by class/instructor/period.
- **Revenue** — studio↔client income by service/period (studio business revenue — distinct from platform subscription billing).
- **Clients** — new/returning/at-risk, membership status.
- Each report has filters (date range, instructor, service, location), a table + chart view, and consistent empty/loading/error states (`frontend-architecture-and-client-experience.md`).

## Trend Analysis

- Time-series comparison across periods with drill-down from a KPI to its underlying report; trends are descriptive (the predictive/recommendation layer is AI, `ai-capability-strategy.md`).

## Export Experiences

- Any report exports to CSV (data) and PDF (presentation) for the current filter set; exports are generated server-side and respect the requester's role/tenant scope.
- Exports never include data the user couldn't view in-app; PII in exports follows `privacy-and-compliance.md`.

## Scheduled Reports

- A studio can schedule a report (e.g. weekly revenue) to be delivered via the notification pipeline (`notifications-ux.md`) to chosen recipients; schedules are managed in settings and auditable.

## Role-Based Visibility

- Report access follows `docs/architecture/authorization-model.md`: StudioOwner/Admin see full studio reports incl. revenue; Receptionist sees operational (bookings/attendance) without revenue; Instructor sees only their own classes/attendance; Client sees only their own history.
- Visibility is server-enforced; a hidden report is not the security boundary.

## Tenant Scoping

- All reports are strictly tenant-scoped; cross-tenant data is never combined (per `reporting-and-analytics.md` Tenant Scoping). Read models back the reports (`domain/read-models.md`).

## Follow-Up Implementation Tasks

- Build the studio dashboard + KPI tiles with period comparison.
- Build the standard reports (bookings/attendance/revenue/clients) with filters, table+chart, and role gating.
- Build CSV/PDF export and scheduled-report delivery over the notification pipeline.

## References

- `docs/architecture/reporting-and-analytics.md`
- `docs/architecture/authorization-model.md`
- `docs/architecture/privacy-and-compliance.md`
- `docs/ui/blueprints/billing-subscription-ux.md`
- `docs/ui/blueprints/notifications-ux.md`
- `docs/ui/contracts/data-access-patterns.md`
- `docs/ui/contracts/frontend-architecture-and-client-experience.md`
