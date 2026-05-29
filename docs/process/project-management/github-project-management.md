# GitHub Project Management for FlowOS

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

## GitHub entities mapping

- Milestone -> GitHub Milestone
- Epic -> GitHub Issue using `Epic` template + `type:epic`
- Feature/Story -> GitHub Issue using `Feature` template + linked epic
- Task -> GitHub Issue using `Task` template + linked parent issue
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
- Risk (`Low`, `Medium`, `High`)

## Mandatory issue links

- Every Feature/Task must link to an Epic.
- Every issue must belong to a Milestone unless explicitly marked `no-milestone`.
- Bugs caused by recent changes should link to the originating issue/PR.

## Delivery cadence

- Weekly triage: backlog grooming, bug prioritization
- Sprint planning: select Ready items
- Mid-sprint review: risk and blocker check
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

- `docs/process/project-management/milestones-roadmap.md`
- `docs/process/project-management/label-taxonomy.md`
- `docs/process/project-management/issue-traceability-rules.md`
- `docs/process/project-management/collaboration-workflow.md`
- `docs/process/project-management/github-bootstrap-m0-m1.md`
- `scripts/github/README.md`
- `.github/ISSUE_TEMPLATE/*`
- `.github/pull_request_template.md`
