# Testing Strategy

Trace ID: TRC-TESTING-STRATEGY-001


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
- Runner: Microsoft.Testing.Platform (`global.json` → `test.runner`), test projects on `xunit.v3`.
- `coverlet.MTP` via `dotnet test --solution FlowOS.sln --coverlet --coverlet-output-format cobertura`.
- Test result format: `trx`.
- Coverage format: `cobertura` XML (`coverage.cobertura.<timestamp>.xml`, one directory per test module).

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

### M0 Policy (current)

- Advisory thresholds only — no blocking enforcement.
- Baseline measured at M0 completion: **59.5% aggregate line coverage** (701/1178 lines).
- Per-project baseline snapshot (2026-06-02):

  | Test project | Baseline |
  |---|---|
  | Unit.Scheduling.Domain | 83.1% |
  | Unit.CRM.Domain | 70.2% |
  | Integration.FirstSlice | 69.2% |
  | Integration.Booking.Domain | 68.0% |
  | Unit.Attendance.Domain | 68.8% |
  | Architecture | 67.2% |
  | Integration.Attendance.Domain | 63.6% |
  | Unit.Booking.Domain | 59.5% |
  | Integration.Notifications | 56.2% |
  | Unit.Notifications.Domain | 27.5% |

- `Unit.Notifications.Domain` at 27.5% is the lowest baseline; notification domain coverage should be prioritized in M1.
- Owner may temporarily waive advisory guidance with documented rationale.

### M1 Policy (advisory targets — not yet blocking)

Advisory targets to drive improvement during M1 delivery:

- Aggregate line coverage: **≥ 65%** (advisory; up from 59.5% baseline).
- Per-module advisory floor: **≥ 50%** for any module with meaningful domain behavior.
- `Unit.Notifications.Domain` priority target: **≥ 50%** by end of M1.

Promotion criteria for advisory → blocking:

- Aggregate coverage is stable at ≥ 65% for two consecutive CI runs.
- No module is below 50%.
- Coverage collection tooling has been validated as reliable in CI.
- Explicit team decision to promote — no automatic promotion.

Do not introduce blocking thresholds before the promotion criteria are met.

## Considered and deferred

- **BDD / Gherkin acceptance tier (Cucumber-style, e.g. Reqnroll) — DEFERRED (#2384).** A
  business-readable Given/When/Then tier was evaluated and deferred: its primary value
  (non-technical stakeholder collaboration) has no second role to serve in a solo-owner + AI-agent
  team, and its living-documentation value is already carried by the `docs/ui/**` canon and
  `docs/domain/*`. The one real gap — a fast, in-process, feature-level acceptance narrative — is met
  more cheaply by `tests/Integration` xUnit tests named in the `Should_<Behavior>_When_<Condition>`
  style. Reconsider only on a concrete trigger (a non-technical acceptance-criteria author joins; a
  spec-author/implementer role split emerges; the E2E suite needs a faster in-process acceptance tier
  that benefits from Gherkin structure). Full reasoning: `bdd-acceptance-testing-evaluation.md`.

## PR Expectations

Every non-trivial PR must include:

- tests added/updated or explicit reason not required;
- commands run and evidence of results;
- traceability alignment (`Trace IDs`, invariants/events where applicable);
- documentation updates when testing policy/behavior changed.

## References

- `docs/architecture/frontend-testing-spec.md` (TRC-FE-TESTING-001) — E2E, bUnit, and Lighthouse CI tiers, browser profiles, and scenario inventory
- `docs/process/definition-of-done.md`
- `docs/process/quality-gates.md`
- `docs/process/developer-workflow.md`
- `docs/process/project-management/issue-traceability-rules.md`
