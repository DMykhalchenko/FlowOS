# GitHub Projects Governance

## Purpose

Define enforceable governance for using GitHub Projects as FlowOS execution control.

## Core Governance Rules

- GitHub Projects are authoritative execution views.
- Issues alone are not enough.
- Labels alone are not enough.
- Milestones answer "which release".
- Iterations answer "when we work on it".
- Readiness answers "is it prepared".
- Status answers "where it is in execution".
- Relations answer "how work is structured".
- Dependencies answer "what blocks what".

## Required Project Fields

Every active implementation issue in Project scope must carry:

- Project
- Status
- Priority
- Size
- Domain
- Target Milestone
- Risk
- Work Type
- Trace IDs
- Readiness
- Iteration
- Owner Role

Recommended lifecycle values:

- Status: `Backlog`, `Ready`, `In Progress`, `In Review`, `Blocked`, `Done`
- Readiness: `Needs Refinement`, `Design Needed`, `Design Ready`, `Ready`, `Blocked`
- Work Type: `Discovery`, `Design`, `Implementation`, `Testing`, `Documentation`, `Process/Automation`
- Risk: `Low`, `Medium`, `High`

## Minimum Execution Policy

- Non-trivial implementation starts only when required fields and relations are complete.
- Feature/Task hierarchy must use GitHub Relations/Sub-issues as canonical source.
- Dependency state must be represented with GitHub dependency relations, not only text.
- Missing required field(s) move issue to planning correction, not implementation.

## Relation and Dependency Governance

- Parent relation is required for Feature and Task issues.
- Dependency review is mandatory before moving to In Progress.
- Blocked issues must include explicit unblock condition and owner.
- Relations/Sub-issues are canonical hierarchy.
- Issue body links are mirrors only.
- If relation mutation is blocked by tooling, automation must report `Manual Verification Required`.

## Milestone, Iteration, and Readiness Semantics

- Milestone selects the release bucket.
- Iteration selects the active 2-week delivery window.
- Readiness confirms planning completeness.
- Status reflects current execution state.

## PR Governance Link

- PR must close exact implementation issue(s).
- Parent epic is closed only when all required child issues are complete.
- An epic untouched for weeks is reviewed **one by one, never in bulk** (owner, 2026-10-19 15:10, DEC-368): all
  children closed → close it; open children but none in work → `status:deferred` with a comment; the parent of
  active work → keep it. The result is a table.
- A status summary is over the **whole repo**, not only the children of epics, and contains nothing "from
  memory": no measurement, no line (owner, 2026-10-19 10:40).

## References

- `docs/process/project-management/pm-operating-instructions.md`
- `docs/process/project-management/github-project-management.md`
- `docs/process/project-management/project-health-dashboard.md`
