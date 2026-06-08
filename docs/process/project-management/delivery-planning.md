# Delivery Planning

## Purpose

Define FlowOS delivery-planning rules tied to GitHub PM normalization and milestone gates.

## Planning Sequence

Delivery planning happens after PM normalization.

PM normalization means required Project fields, readiness, iteration, relations, dependencies, traceability, acceptance criteria, and test expectations are complete.

Lifecycle reference:
- `docs/process/project-management/delivery-lifecycle.md`
- `docs/process/project-management/planning-cadence.md`

## Gate Rules

- M0 implementation may continue only for `Ready`/`In Progress` items.
- M1 implementation must remain blocked until M0 gates are complete.
- Iterations are 2-week planning buckets.
- Iteration is required for active implementation issues.
- Early feedback guardrails are part of M0 quality-gate delivery.

## Early Feedback Guardrail Implementation Order

1. `#44` dev.ps1 staged local checks
2. `#45` git hooks
3. `#46` CI baseline and PR Process Guard hardening
4. analyzer/lint follow-up tasks

Default iteration fallback:
- `#44`, `#45`, and `#46` may use `M0 Quality Gates` as the default planning iteration when GitHub Project Iteration cannot be verified due to tooling limitations.
- This fallback does not replace milestone, relation, traceability, acceptance-criteria, or test-expectation requirements.

M1 implementation remains blocked until `#44`, `#45`, `#46`, and `#22` quality gates are complete or explicitly waived by owner decision.

## Phase Policy

- Quarterly Planning produces candidate milestone scope.
- Monthly Refinement converts candidate scope into Ready candidates.
- Iteration Planning is the only phase that moves work into active iteration.
- Design Ready and Implementation Ready are distinct states.
- M1 implementation must not start until design/refinement gates for the selected vertical slice are complete or explicitly waived.
- Active iteration planning must be backed by `flowos-github issue audit --phase IterationPlanning` when available; until that command is implemented, apply manual verification and mark output `Manual Verification Required`.
- No issue may be moved into active implementation based only on manual inspection unless automation is unavailable and the owner explicitly accepts `Manual Verification Required`.
- Before setting iteration/project fields manually, use `flowos-github issue sync --issue <N>` to verify and sync current metadata.

## Initial Planning Guidance (Not Commitment)

This allocation is planning guidance, not commitment.

### M0

- I1 Tenant Foundation: `#20`, `#22`, `#37`, `#38`
- I2 Auth and CI Baseline: `#21`, `#39`, `#40`, `#41`
- I3 Quality Gates: `#42`, `#43`, `#44`, `#45`, `#46`, `#47`, `#48`, `#49`, `#53`, `#54`

### M1

- I4 Scheduling Foundation: `#23`
- I5 Booking Lifecycle: `#24`
- I6 Attendance and Notifications: `#25`, `#26`, Client profile baseline issue

## Execution Constraints

- No non-trivial implementation for issues missing required PM metadata.
- Planning updates must preserve canonical GitHub Relations/Sub-issues hierarchy.
- Backlog normalization and relation updates must be performed with `flowos-github` commands or documented thin launchers, not ad-hoc GitHub commands.
- Dependency-driven blockers must be explicit before execution starts.

## Trace IDs

| Trace ID | Scope | Owner doc |
|----------|-------|-----------|
| `TRC-DELIVERY-001` | Iteration planning automation — candidate evaluation, plan generation, iteration assignment | This document / `#115` |
| `TRC-DELIVERY-002` | Delivery capacity calculation and forecasting — size-based capacity sum, historical throughput forecast | This document / `#116` |
| `TRC-DELIVERY-003` | Release readiness evaluation — gate-based verdict from snapshot and drift report inputs | This document / `#117` |

## References

- `docs/process/project-management/pm-operating-instructions.md`
- `docs/process/project-management/github-projects-governance.md`
- `docs/process/project-management/project-health-dashboard.md`
