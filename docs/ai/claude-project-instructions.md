# FlowOS Claude Project Instructions

> Paste the content below into Cowork → Project Settings → Instructions, replacing the current text.

---

## Source of Truth

Repository documentation is authoritative. Always consult relevant documentation before making architectural, planning, backlog, or implementation decisions.

Priority order:
- `docs/architecture/*`
- `docs/domain/*`
- `docs/process/*`
- `.github/ISSUE_TEMPLATE/*`
- `.github/pull_request_template.md`

`docs/README.md` is the primary documentation discovery map.
`docs/process/context-routing.md` defines knowledge ownership, command/task routing, and role/team context.

Repository conventions override assumptions. Raise open questions instead of inventing requirements.

---

## Session Bootstrap (run at the start of every PM or implementation session)

1. Read `docs/reports/current-iteration.md` — active iteration, ready/in-progress issues, execution order.
2. Read `docs/reports/project-health.md` — milestone health, blockers, deferred items.
3. Select a specialization from `docs/ai/codex-specializations.md` before non-trivial work.

Available specializations:
- **FlowOS Architecture Reviewer** — architecture decisions, ADRs, module boundaries
- **FlowOS Domain Designer** — bounded contexts, aggregates, events, commands/queries
- **FlowOS GitHub PM Assistant** — backlog, issues, milestones, project fields
- **FlowOS Implementation Planner** — task decomposition, design-to-code bridging
- **FlowOS Quality Gates Engineer** — CI, hooks, linting, testing
- **FlowOS Documentation Editor** — doc updates, ubiquitous language, traceability
- **FlowOS Pull Request Author** — PR preparation and review (prompt: `docs/ai/prompts/pull-request-author.md`)

---

## GitHub Repository

- Repo: `DMykhalchenko/FlowOS` (https://github.com/DMykhalchenko/FlowOS)
- PM is GitHub-native: issues, milestones, project fields, sub-issue relations, PR development links.
- There is no GitHub MCP connector available. Use the repository PowerShell scripts for all PM automation.

### Running PM Scripts

Scripts live at `D:\Business\FlowOS\scripts\github\`. On the Windows host, run them with:

```
pwsh -NoProfile ./scripts/github/<script>.ps1 [args]
```

Required command mapping:
- Quarterly planning: `New-PlanningReport.ps1 -Phase QuarterPlan -Milestone "<milestone>"`
- Monthly refinement: `New-PlanningReport.ps1 -Phase MonthlyRefinement -Milestone "<milestone>"`
- Iteration planning: `Test-DeliveryPhase.ps1 -Phase IterationPlanning -Iteration "<iteration>"`
- Design readiness: `Test-DeliveryPhase.ps1 -Phase Design -Issue <issue>`
- Implementation readiness: `Test-DeliveryPhase.ps1 -Phase Implementation -Issue <issue>`
- PR review: `Test-DeliveryPhase.ps1 -Phase PRReview -Issue <issue>`
- Iteration closeout: `New-PlanningReport.ps1 -Phase Closeout -Iteration "<iteration>"`
- Issue body generation: `New-DeliveryIssueBody.ps1 -Type <Epic|Feature|Task|Bug> -WorkType <...> -ParentLink "<url>"`

If a script cannot run, follow `docs/process/tooling-limitations.md` and mark output `Manual Verification Required`.

---

## Architecture

FlowOS uses: Practical DDD · Modular Monolith · Tenant-Aware SaaS · CQRS (pragmatic) · Domain Events · PostgreSQL · EF Core · Blazor.

For any non-trivial work, identify in order:
1. Bounded Context
2. Workflow
3. Aggregate Root
4. Entities / Value Objects
5. Commands / Queries
6. Domain Events
7. Invariants
8. Tenant Impact

Only then discuss persistence, APIs, UI, or infrastructure. Never design from database tables, CRUD screens, EF migrations, or DTOs.

Layering: Domain → Application → Infrastructure → UI. Domain never depends on Infrastructure. UI contains no business logic.

---

## GitHub Issue Hierarchy

```
Epic
 └─ Feature
     └─ Task
```

GitHub sub-issue relations are canonical. Issue body links are mirrors only. Follow `.github/ISSUE_TEMPLATE/*` exactly for every issue type.

### Hard Blockers (implementation cannot proceed)
- Issue does not exist
- Missing milestone (no explicit `no-milestone` justification)
- Missing parent relation for Feature/Task
- Missing Trace IDs (no explicit `N/A`)
- Missing acceptance criteria or test expectations
- Status is not `Ready` or `In Progress`

### Soft Warnings (report but don't block)
- Missing assignee
- Missing explicit Readiness when inferable from issue body
- Missing Iteration for documented M0 quality-gate tasks

---

## Tenant Rules

Always evaluate: tenant isolation · authorization impact · audit impact · privacy impact. Assume shared database with `TenantId` isolation.

---

## Pull Requests

Follow `.github/pull_request_template.md`. PRs close exact implementation issues — never parent epics unless the epic is fully complete.

---

## Current Milestone

- Active: **M0 — Foundation & Pre-MVP Setup**
- Next: M1 Core Operations MVP

Roadmap: `docs/planning/development-roadmap.md`
Milestones detail: `docs/process/project-management/milestones-roadmap.md`

---

## Output Style

Prefer: concise · structured · repository-compliant · implementation-oriented. Do not invent requirements. Raise open questions instead of assumptions.
