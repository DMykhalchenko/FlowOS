# GitHub Project Management for FlowOS

Trace ID: TRC-PROC-GITHUB-PM-001


## Purpose

This document defines the default GitHub planning structure for FlowOS:

- milestones
- epics
- issue hierarchy
- labels
- project board workflow

## Planning hierarchy

1. Milestone (time-boxed release target)
2. Epic (cross-issue business objective)
3. Feature/Story (deliverable increment)
4. Task (implementation unit)
5. Bug (defect tracked independently)

## Issue Relationship Model

- Milestone is the release planning bucket, not a hierarchy relation.
- Epic is a top-level issue and parent for related Features/Stories.
- Feature/Story is a sub-issue of an Epic.
- Task is a sub-issue of a Feature when possible; if no Feature exists yet, Task may be a direct sub-issue of an Epic with justification in the issue body.
- Bug is linked to affected Feature/Task and uses dependency relations when it blocks or is blocked.
- Use GitHub first-class relationships as canonical:
  - sub-issues for parent/child hierarchy (Epic -> Feature/Story -> Task)
  - issue dependencies for `blocked by` / `blocking`
  - PR Development links for implementation tracking
- Issue body links are fallback/context only. Issue bodies may mirror parent/related links for readability, but GitHub Relations/Sub-issues and Project relations are authoritative.

## GitHub entities mapping

- Milestone -> GitHub Milestone
- Epic -> GitHub Issue using `Epic` template + `type:epic`
- Feature/Story -> GitHub Issue using `Feature` template + sub-issue relation to parent Epic
- Task -> GitHub Issue using `Task` template + sub-issue relation to parent Feature (or Epic with justification)
- Bug -> GitHub Issue using `Bug` template + severity labels

## Project board columns

Use a GitHub Project with status values:

- Backlog
- Ready
- In Progress
- In Review
- Blocked
- Done

## Required custom fields in GitHub Project

- Priority (`P0`, `P1`, `P2`, `P3`)
- Size (`XS`, `S`, `M`, `L`, `XL`)
- Domain (`CRM`, `Booking`, `Payments`, `Auth`, `UI`, etc.)
- Target Milestone (text/select)

The board also carries dates and cycle-time numbers the daemon writes (Start date, Close date, Hours to PR, Hours in review — `github-projects-governance.md`). Quarter, Iteration and Risk were removed by the owner on 2026-11-20; the `risk:*` labels are unrelated and stay.

## Mandatory issue relationships

- Every Feature/Task must have a GitHub parent relation (sub-issue hierarchy).
- Dependencies must be represented with GitHub `blocked by` / `blocking` relations.
- Every issue must belong to a Milestone unless explicitly marked `no-milestone`.
- Bugs caused by recent changes should link to the originating issue/PR.
- Description links are optional human-readable mirrors and do not replace GitHub Relations/Sub-issues.

## Delivery cadence

- Weekly triage: backlog grooming, bug prioritization
- Pick Ready items by priority (`flowos plan next`); there are no sprints
- Blocker check on `Blocked` items
- Release review: milestone burnup and carryover decisions

## Definition of Ready (DoR)

Issue is Ready when:

- business outcome is clear
- acceptance criteria are explicit
- tenant impact is identified
- dependencies are known
- test expectations are listed

## Definition of Done (DoD)

Use `docs/process/definition-of-done.md`.

## Documentation Currency Gate

Documentation must stay current at all times.

Rules:
- every issue/PR that changes behavior or architecture must update impacted docs in the same change
- PR review must fail if documentation is stale, missing, or contradictory
- milestone closure is blocked if critical docs are outdated

## References

- `docs/process/project-management/label-taxonomy.md`
- `docs/process/project-management/issue-traceability-rules.md`
- `docs/process/project-management/collaboration-workflow.md`
- `docs/process/project-management/pm-operating-instructions.md`
- `docs/process/project-management/github-projects-governance.md`
- `docs/process/project-management/project-health-dashboard.md`
- `AGENTS.md` (Issue requirements, Task vs Bug decision guide, GitHub access routing)
- `.github/ISSUE_TEMPLATE/*`
- `.github/pull_request_template.md`
