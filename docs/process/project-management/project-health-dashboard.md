# Project Health Dashboard

## Purpose

Define repository-level health checks for GitHub PM quality and delivery readiness.

## Health Checks

- Missing Project
- Missing Iteration
- Missing Readiness
- Missing Parent Relation
- Missing Dependencies
- Missing Trace IDs
- Missing Milestone
- Blocked without unblock condition
- M1 work started before M0 gates
- PR without exact closing issue
- Parent epic closed while required children remain open
- Missing local quality gate evidence in PR
- PR Process Guard passed but GitHub Metadata fields are empty
- Implementation PR opened before issue passes Project/Iteration/Readiness checks
- PR claims tests ran but command evidence is missing
- PR closes parent Epic instead of exact implementation issue
- Epic has implementation issues but no design/refinement issue when design is unstable
- Active iteration contains Backlog or Needs Refinement items
- Implementation issue is In Progress without Design Ready or Ready
- PR opened for an issue still marked Design Needed
- Closed issue has open required children
- Iteration closeout has unfinished items without carry-over/defer/close decision
- Monthly refinement backlog has items missing parent relation, traceability, milestone, or owner role
- Quarter plan contains milestone outcomes with no mapped epics

## Target State

- Zero active implementation issues missing Project, Iteration, Readiness, Trace IDs, or parent relation.
- Zero M1 implementation issues in `Ready`/`In Progress` before M0 gates pass.

## Operating Rule

Any failing health check moves issue(s) into planning correction workflow before continued implementation.

## Reporting Guidance

When health checks fail, report for each failure:

- Missing field
- Why it matters
- Recommended correction
- Whether implementation is blocked

## Automation-backed Health Checks

- Backlog normalization and relation audit: `flowos-github backlog normalize` / `flowos-github relation repair`
- Issue metadata sync and advisory: `flowos-github issue sync --issue <N>`
- Missing Project / Iteration / Readiness: `flowos-github issue audit --phase` *(not yet implemented — manual verification required)*
- Phase reports: `flowos-github report planning` *(not yet implemented — manual verification required)*

## References

- `docs/process/project-management/codex-pm-operating-instructions.md`
- `docs/process/project-management/github-projects-governance.md`
- `docs/process/project-management/delivery-planning.md`
