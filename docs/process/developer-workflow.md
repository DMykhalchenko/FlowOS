# Developer Workflow

## Purpose

Define the expected day-to-day FlowOS implementation workflow with testing and quality-gate expectations.

## Standard Flow

1. Confirm issue readiness and process metadata.
2. Implement small, vertical, bounded changes.
3. Run local quality gates.
4. Update docs when behavior/contracts/policy change.
5. Open PR with required metadata, testing evidence, and traceability.

## Pre-Implementation Checks

- Issue has milestone, type/priority/domain labels, and required body fields.
- Parent relation is set for Feature/Task issues.
- Scope aligns with module boundaries and tenant/security constraints.

## Implementation and Testing Expectations

- Follow `docs/architecture/testing-strategy.md`.
- Add/update tests in owning layer.
- Explicitly include tenant isolation tests for critical tenant-owned flows.
- Include invariant/event/command-query-oriented tests when relevant.

## Local Quality Gate

Before push, run local CI entrypoint and confirm:

- build succeeds;
- relevant tests pass;
- coverage collection runs for non-trivial changes (`./dev.ps1 coverage`);
- warnings/errors are reviewed;
- no documentation drift for changed behavior/policy.

For container-related changes, run Podman smoke checks when Podman is available:

- `podman build --file Containerfile --tag flowos-web:local-smoke .`
- `podman-compose -f compose.yaml config`

## Pull Request Expectations

Use `.github/pull_request_template.md` and include:

- exact closing issue link;
- commands run and results;
- traceability block (`Trace IDs`, invariants, events, tests updated);
- risk/rollback notes.

## Coverage and Governance Notes

- Coverage thresholds may be advisory or blocking depending on rollout stage.
- Even during advisory stage, missing test evidence is not acceptable for non-trivial changes.

## References

- `docs/architecture/testing-strategy.md`
- `docs/process/quality-gates.md`
- `docs/process/local-tooling-environment.md`
- `docs/process/definition-of-done.md`
- `docs/process/project-management/codex-pm-operating-instructions.md`
