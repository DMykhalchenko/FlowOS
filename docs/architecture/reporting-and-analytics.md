# Reporting and Analytics

Trace ID: TRC-REPORTING-001

## Types

- Operational reporting (daily operations)
- Product analytics (feature usage/flows)
- Business analytics (revenue, retention, occupancy)
- SaaS usage analytics (plan/capacity metrics)

## Dashboards

Tenant dashboards:
- bookings, attendance, no-shows, memberships, payments

Platform dashboards:
- tenant growth, plan usage, platform billing health, integration health

## Data Strategy

- Query directly when scope/performance is simple.
- Use read models for cross-aggregate views and UX-optimized queries.
- Use background aggregation for heavy/periodic analytics.

## Required Metrics

- retention metrics
- revenue metrics
- occupancy metrics
- no-show metrics
- SaaS usage metrics

## MVP Constraint

- No separate external analytics database in MVP.
- Prefer PostgreSQL + read models first.

## Tenant Scoping

- all tenant-facing analytics must be tenant-scoped
- platform-wide views restricted to platform roles
