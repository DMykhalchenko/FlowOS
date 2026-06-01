# Testing Strategy

## Purpose

Define the canonical FlowOS testing architecture, ownership model, and coverage expectations for M0+ delivery.

## Canonical Test Solution Structure

Use this structure as the target layout:

- `tests/Architecture/*` for architecture and boundary tests.
- `tests/Domain/*` for aggregate/invariant/domain-policy tests.
- `tests/Application/*` for command/query handlers, orchestration, and event emission contracts.
- `tests/Infrastructure/*` for persistence/messaging/integration adapter behavior.
- `tests/Integration/*` for module and cross-cutting integration flows with real dependencies where practical.
- `tests/Contract/*` for API/event contract compatibility tests.
- `tests/UI/*` for Blazor/component-level behavior tests.
- `tests/Smoke/*` for deployment/runtime smoke checks.
- `tests/Regression/*` for fixed-defect regression protection.

## Test Types and Intent

### Unit and Domain

- Validate pure business logic and aggregate invariants.
- Enforce explicit positive/negative invariant scenarios.
- No network or external services.

### Application

- Validate command/query behavior at application boundary.
- Verify emitted domain/integration events where applicable.
- Verify tenant scope guard behavior for tenant-owned flows.

### Infrastructure and Integration

- Validate EF mappings, migrations, tenant filters, transaction boundaries, idempotency.
- Validate integration adapter behavior (messaging, auth, external gateways).
- Prefer deterministic and repeatable setup/teardown.

### Contract

- Validate stable API/event contracts and compatibility rules.
- Cover contract changes with explicit versioning expectations when needed.

### UI, Smoke, Regression

- UI/component tests cover critical interaction logic.
- Smoke tests validate runtime baseline after build/deploy steps.
- Regression tests are required for production-impacting defects and high-risk changes.

## Ownership Rules

- Module owners own tests for their module behavior.
- Shared platform/building-block owners own cross-cutting guard and foundation tests.
- A change that introduces behavior must include or update tests in the owning layer.
- Reviewer enforces ownership alignment during PR review.

## Naming Conventions

- Test projects: `FlowOS.Tests.<Layer>[.<Module>]`.
- Test classes: `<UnitUnderTest>Tests`.
- Test methods: `Should_<ExpectedBehavior>_When_<Condition>`.
- Regression tests: include issue ID in test name or class comment when practical.

## Tenant Isolation Expectations

Critical tenant-scoped flows must test:

- no cross-tenant read leakage;
- no cross-tenant write leakage;
- tenant context propagation through command/query and event paths;
- tenant-safe background/async behavior where applicable.
- tenant-scope guard behavior (`RequireTenant`, `EnsureTenantAccess`, and explicit global scope checks).

Tenant-isolation enforcement gate baseline (M0 #98):

- keep architecture-level tenancy tests in `tests/Architecture/*`;
- run them in default local/CI test flows (`dotnet test`, `./dev.ps1 test`, `./dev.ps1 ci`);
- treat missing tenant-isolation evidence for critical tenant-owned changes as a quality-gate failure.

## Architecture Dependency Enforcement Baseline (M0 #101)

FlowOS enforces documented dependency boundaries with executable architecture tests in `tests/Architecture/*`.

Current baseline checks:

- BuildingBlocks projects do not reference module projects.
- Platform Domain does not reference Infrastructure projects.
- Platform module projects do not reference foreign module internals.
- Web project does not reference domain-layer projects directly.

Traceability mapping:

- `docs/architecture/module-boundaries.md` -> `ProjectDependencyRulesTests.BuildingBlocks_DoesNotReferenceModules`
- `docs/architecture/module-boundaries.md` -> `ProjectDependencyRulesTests.PlatformDomain_DoesNotReferenceInfrastructure`
- `docs/architecture/module-boundaries.md` -> `ProjectDependencyRulesTests.PlatformModule_DoesNotReferenceOtherModuleProjects`
- `docs/architecture/module-boundaries.md` and `docs/architecture/solution-structure.md` -> `ProjectDependencyRulesTests.Web_DoesNotReferenceDomainProjects_Directly`

Quality-gate integration:

- Architecture dependency tests run in default test flows:
  - `dotnet test`
  - `./dev.ps1 test`
  - `./dev.ps1 ci`
- Dependency-boundary regressions are treated as quality-gate failures for M0 platform foundation work.

## Invariant / Event / Command-Query Expectations

- Invariant tests must cover both valid and rejected transitions.
- Event tests must validate expected event emission (or intentional absence).
- Command/query tests must validate input-to-outcome behavior and error-code stability.

## Coverage Collection Strategy

- Collect coverage in local CI entrypoint and GitHub CI where feasible.
- Use consistent tooling and formats suitable for CI artifacts and summary reporting.
- Coverage is a governance signal, not a substitute for scenario quality.

Selected tooling:
- `coverlet.collector` via `dotnet test --collect:"XPlat Code Coverage"`.
- Test result format: `trx`.
- Coverage format: `cobertura` XML (`coverage.cobertura.xml`).

## Coverage Reporting Strategy

- Report at least:
  - total line coverage trend;
  - module/test-project level report files;
  - changed-files coverage (when available);
  - critical test-suite pass/fail status.
- Surface coverage summary in CI logs and/or PR checks.
- Preserve CI coverage artifacts for follow-up inspection and audit.

## Coverage Threshold Policy

Use two threshold classes:

- Advisory thresholds: warning-level guidance to drive improvement.
- Blocking thresholds: enforced minimums for protected branches.

Initial M0 policy:

- advisory thresholds enabled first;
- blocking thresholds introduced only after baseline stability is proven;
- owner may temporarily waive blocking threshold with documented rationale.
- Do not introduce arbitrary blocking thresholds before baseline measurement is established.

## PR Expectations

Every non-trivial PR must include:

- tests added/updated or explicit reason not required;
- commands run and evidence of results;
- traceability alignment (`Trace IDs`, invariants/events where applicable);
- documentation updates when testing policy/behavior changed.

## References

- `docs/process/definition-of-done.md`
- `docs/process/quality-gates.md`
- `docs/process/developer-workflow.md`
- `docs/process/project-management/issue-traceability-rules.md`
- `docs/quality/testing-strategy.md` — compact testing checklist aligned with this document
