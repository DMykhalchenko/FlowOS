# Delivery Lifecycle

Trace ID: TRC-PROC-DELIVERY-001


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

> **Tooling update:** the phase-scoped `--phase <Name>` commands originally planned here were never implemented as such, but `flowos preplan` (governance drift, metrics, TODO markers, CI health) and `flowos audit <N>` (per-issue governance/readiness check) now cover this ground without phase-parameterization. Where neither gives a direct signal for a phase below, apply the manual fallback procedure and mark the output `Manual Verification Required`.

### Quarterly Planning

- CLI command: `flowos preplan --milestone "<milestone>"`
- expected output: quarter planning report with milestone scope, risks, and candidate refinement backlog
- mutation: read-only
- fallback: manually review open issues in the milestone; record findings; mark output `Manual Verification Required`

### Monthly Refinement

- CLI command: `flowos preplan --milestone "<milestone>"`
- expected output: monthly refinement report with decomposition, readiness gaps, and dependency notes
- mutation: read-only
- fallback: manually review issue readiness gaps; mark result `Manual Verification Required`

### Iteration Planning

- CLI command: `flowos audit <N>` per candidate issue (no iteration-wide batch form yet)
- expected output: governance pass/fail per issue and blockers
- mutation: read-only
- fallback: manually verify each candidate issue against DoR; list manual checks performed

### Design

- CLI command: `flowos audit <issue>`
- expected output: governance pass/fail design-readiness result for the issue
- mutation: read-only
- fallback: manually verify design readiness; mark as `Manual Verification Required`

### Implementation

- CLI command: `flowos audit <issue>` (governance) and `flowos issue validate <issue>` (DoR check, posts context)
- expected output: implementation readiness result including missing PM metadata
- fallback: use `flowos issue validate` output; treat warnings as non-blocking for M0 unless hard blockers are present

### PR Review

- CLI command: `flowos pr validate <N>` — blocking PR body completeness check (runs in CI)
- expected output: PR review readiness with exact issue-traceability checks
- fallback: rely on `flowos pr validate` output and manual verification before merge

### Iteration Closeout

- CLI command: `flowos preplan --milestone "<milestone>"` (closest current equivalent; not iteration-scoped)
- expected output: closeout report listing completed items, carry-over, blockers, and follow-up actions
- fallback: manually review iteration items; produce closeout evidence; mark `Manual Verification Required`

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

# Apply field sync after issue moves (no dry-run mode — safe to run directly)
flowos sync

# Close the milestone
gh api -X PATCH repos/DMykhalchenko/FlowOS/milestones/<number> -f state=closed
```

Full runbook: `docs/process/project-management/milestone-closure-runbook.md`

---

## Tooling Limitation Rule

If Project v2 or Relations mutation is unavailable, run read-only audit scripts, then follow manual fallback steps from automation output. Do not claim mutation success without post-condition verification.

## References

- `docs/process/project-management/github-projects-governance.md`
- `docs/process/project-management/project-health-dashboard.md`
- `docs/process/tooling-limitations.md`
