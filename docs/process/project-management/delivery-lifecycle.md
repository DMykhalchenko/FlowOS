# Delivery Lifecycle

## Purpose

Define the canonical FlowOS delivery lifecycle so planning, refinement, implementation, and closeout follow repeatable governance with explicit outputs.

## Phase 1: Quarterly Planning

Purpose:
- select milestone/quarter outcomes
- identify epics and feature chains
- decide M0/M1/M2 priority
- define quarter-level risks and gates

Required outputs:
- milestone scope
- epic list
- target domains
- risk list
- gate list
- candidate monthly refinement backlog

## Phase 2: Monthly Refinement

Purpose:
- decompose epics into features/tasks
- resolve design gaps
- ensure traceability
- identify blockers before iteration planning

Required outputs:
- refined feature/task backlog
- design-needed items
- implementation candidates
- dependencies
- owner role
- no-milestone/no-iteration justification where applicable

## Phase 3: Iteration Planning

Purpose:
- select Ready work for the active 2-week iteration
- assign Status, Readiness, Iteration, Priority, Size, Risk, Owner Role
- verify relations and dependencies

Required outputs:
- iteration backlog
- committed implementation tasks
- explicit blocked/deferred items
- health-check report

## Phase 4: Design

Purpose:
- define bounded context, workflow, aggregate, entities/value objects, events, commands/queries, typed errors, tenant rules
- update docs before implementation starts

Rules:
- separate design work from implementation when domain/architecture is unstable
- design tasks may be children of a Feature or Epic
- do not start from database tables, CRUD pages, EF migrations, or UI-first assumptions

## Phase 5: Implementation

Purpose:
- implement only Ready/In Progress issues
- keep PRs linked to exact implementation issues
- preserve traceability and test expectations

## Phase 6: PR Review

Purpose:
- validate PR metadata
- validate exact closing issue
- validate tests and docs
- validate tenant/security/privacy impact
- validate project health feedback

## Phase 7: Iteration Closeout

Purpose:
- close completed work
- move unfinished work deliberately
- record blockers
- update project health dashboard
- prepare next refinement input

## Tooling Limitation Rule

If Project v2 or Relations mutation is unavailable, run read-only audit scripts, then follow manual fallback steps from automation output. Do not claim mutation success without post-condition verification.

## References

- `docs/process/project-management/delivery-planning.md`
- `docs/process/project-management/github-projects-governance.md`
- `docs/process/project-management/project-health-dashboard.md`
- `docs/process/tooling-limitations.md`
