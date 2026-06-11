# Risks and Assumptions

Trace ID: TRC-PRODUCT-RISKS-001

## Product Risks

- scope creep from broad feature vision
- unclear ownership boundaries between modules
- UX inconsistency across public/client/admin surfaces

## Technical Risks

- tenant isolation gaps in queries/events/jobs
- payment webhook integrity/idempotency failures
- localization key drift and incomplete translations
- integration contract drift (Meta/Google/Telegram/n8n)

## Operational Risks

- insufficient monitoring/alerting coverage early
- backup/restore readiness gaps
- delayed incident response runbook maturity

## Assumptions

- modular monolith remains sufficient for early/mid stage
- shared database + TenantId isolation is acceptable for initial SaaS phase
- automation-first testing compensates for no dedicated manual QA

## Mitigation Strategies

- strict tenant isolation tests and review gates
- mandatory payment and webhook contract tests
- staged rollout via feature flags and smoke tests
- periodic backup restore drills
- explicit ADR process for expensive architecture changes
