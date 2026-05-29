# Testing Strategy

## Philosophy

Without manual QA, quality depends on:
- automation-first tests
- CI gates
- small vertical slices
- explicit acceptance criteria
- observability and dogfooding
- safe rollout controls

Every non-trivial feature must include tests.

## Test Pyramid

- Unit tests
- Domain tests
- Application tests
- Integration tests
- API tests
- Blazor component tests
- Contract tests
- E2E smoke tests
- Regression tests

Not every feature needs full E2E coverage.

## Domain Tests

Validate business rules without DB.

## Application Tests

Validate command/query behavior, emitted events, tenant rules.

## Integration Tests

Use real PostgreSQL (containerized preferred):
- EF mappings
- migrations
- tenant filters
- transactions
- idempotency

## Tenant Isolation Tests

- no cross-tenant read/write
- jobs and events keep `TenantId`
- tenant-scoped reports

## Payment and Webhook Tests

- signature validation
- duplicate/out-of-order webhook handling
- reconciliation
- idempotency

## Localization Tests

- typed errors + stable codes
- localization in API/UI only
- missing keys detectable

## Quality Gates

CI must run:
- build
- analyzers/format checks
- unit/domain/application tests
- integration tests where feasible
- migration validation
- security-sensitive tests

No merge when critical tests fail.
