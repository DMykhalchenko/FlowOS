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

## Required Automation Per Phase

### Quarterly Planning

- required command: `pwsh -NoProfile ./scripts/github/New-PlanningReport.ps1 -Phase QuarterPlan -Milestone "<milestone>"`
- expected output: quarter planning report with milestone scope, risks, and candidate refinement backlog
- mutation: read-only
- fallback: if GitHub Project/Relations access is unavailable, follow `docs/process/tooling-limitations.md`, record failure reason, and mark output `Manual Verification Required`

### Monthly Refinement

- required command: `pwsh -NoProfile ./scripts/github/New-PlanningReport.ps1 -Phase MonthlyRefinement -Milestone "<milestone>"`
- expected output: monthly refinement report with decomposition, readiness gaps, and dependency notes
- mutation: read-only
- fallback: if GitHub Project/Relations access is unavailable, use manual checklist fallback and mark result `Manual Verification Required`

### Iteration Planning

- required command: `pwsh -NoProfile ./scripts/github/Test-DeliveryPhase.ps1 -Phase IterationPlanning -Iteration "<iteration>"`
- expected output: PASS/WARN/BLOCKED iteration readiness summary and blockers
- mutation: read-only
- fallback: if project data is unavailable, apply the tooling limitation fallback and explicitly list manual checks still required

### Design

- required command: `pwsh -NoProfile ./scripts/github/Test-DeliveryPhase.ps1 -Phase Design -Issue <issue>`
- expected output: PASS/WARN/BLOCKED design readiness result for the issue
- mutation: read-only
- fallback: use manual readiness verification steps and mark as `Manual Verification Required` when automation cannot complete

### Implementation

- required command: `pwsh -NoProfile ./scripts/github/Test-DeliveryPhase.ps1 -Phase Implementation -Issue <issue>`
- expected output: PASS/WARN/BLOCKED implementation readiness result including missing PM metadata
- mutation: read-only
- fallback: follow tooling fallback steps; for eligible M0 cases, treat warnings as non-blocking unless hard blockers are present

### PR Review

- required command: `pwsh -NoProfile ./scripts/github/Test-DeliveryPhase.ps1 -Phase PRReview -Issue <issue>`
- expected output: PASS/WARN/BLOCKED PR review readiness with exact issue-traceability checks
- mutation: read-only
- fallback: record command failure and execute documented manual verification checks before merge

### Iteration Closeout

- required command: `pwsh -NoProfile ./scripts/github/New-PlanningReport.ps1 -Phase Closeout -Iteration "<iteration>"`
- expected output: closeout report listing completed items, carry-over, blockers, and follow-up actions
- mutation: read-only
- fallback: produce manual closeout evidence and mark report `Manual Verification Required` when automation is unavailable

## Phase 8: Milestone Closeout

Purpose:
- confirm release tag exists and follows SemVer policy
- triage all open issues remaining in the milestone
- move carryover to next milestone; defer unstarted future scope to no-milestone
- close the milestone only after open issue count reaches zero
- sync project fields for moved issues

Required command sequence:

```sh
# Review open issues still in the milestone
gh issue list --milestone "<milestone-title>" --state open

# Apply field sync after issue moves
flowos-github backlog sync --dry-run
flowos-github backlog sync

# Close the milestone
gh api -X PATCH repos/DMykhalchenko/FlowOS/milestones/<number> -f state=closed
```

Full runbook: `docs/process/project-management/milestone-closure-runbook.md`

---

## Tooling Limitation Rule

If Project v2 or Relations mutation is unavailable, run read-only audit scripts, then follow manual fallback steps from automation output. Do not claim mutation success without post-condition verification.

## References

- `docs/process/project-management/delivery-planning.md`
- `docs/process/project-management/github-projects-governance.md`
- `docs/process/project-management/project-health-dashboard.md`
- `docs/process/tooling-limitations.md`
