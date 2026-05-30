# Quality Gates

## Purpose

Define required local and CI quality gates, including testing and coverage governance.

## Mandatory Gates

Minimum required gates:

1. restore
2. build
3. tests (relevant automated suites)
4. process guard checks for issue/PR metadata

## Testing Gate Expectations

- Testing policy source: `docs/architecture/testing-strategy.md`.
- Critical tenant-scoped changes require tenant isolation test evidence.
- Invariant/event/command-query-sensitive changes require targeted tests.
- Regression-sensitive fixes require regression test decision/evidence.

## Coverage Governance

Coverage is tracked in two modes:

- advisory (warn and report trend);
- blocking (enforced minimum threshold).

Default rollout:

- start advisory while baseline stabilizes;
- promote to blocking when coverage collection is reliable and agreed.

When blocking thresholds are not active, PRs still must provide test evidence.

Coverage workflow baseline:

- Local: `./dev.ps1 coverage` (build + tests + coverage collection).
- CI: `dotnet test` with `XPlat Code Coverage` and `trx` logs.
- Artifacts: coverage/test results uploaded from `artifacts/coverage`.
- Retention: 14 days by default for CI coverage artifacts.
- Visibility:
  - solution-level summary in CI job summary;
  - per-test-project cobertura files retained as artifacts;
  - architecture and tenant-isolation test visibility included via their test projects.

## Local vs CI

- Local gate is fast feedback and pre-push safety.
- CI gate is the authoritative merge gate.
- Local bypass cannot override CI failures.

## PR Requirements

PR must include:

- commands run (or explicit reason not run);
- test evidence summary;
- coverage statement when coverage tooling is active;
- traceability block updates for non-trivial changes.

## Failure Handling

- Gate failures must be addressed before merge.
- If temporary waiver is approved, record rationale in PR notes.
- Repeated failures should result in workflow/tooling hardening tasks.

## References

- `docs/architecture/testing-strategy.md`
- `docs/process/local-tooling-environment.md`
- `docs/process/definition-of-done.md`
- `docs/process/project-management/project-health-dashboard.md`
