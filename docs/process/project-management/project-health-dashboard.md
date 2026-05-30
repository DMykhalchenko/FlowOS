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

## References

- `docs/process/project-management/codex-pm-operating-instructions.md`
- `docs/process/project-management/github-projects-governance.md`
- `docs/process/project-management/delivery-planning.md`
