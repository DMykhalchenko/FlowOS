# FlowOS Claude Project Instructions

> Paste the content below into Claude Code → Project Settings → Instructions, replacing the current text.

---

## Primary Entry Point

`AGENTS.md` (checked into the repo) is authoritative. This document extends it with session bootstrap context, specialization routing, and PM command mapping. When the two conflict, `AGENTS.md` wins.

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

## Session Bootstrap

Run at the start of every PM or implementation session:

1. **Read `.tmp/flowos/context-index/flowos-context-guide.md`** if it exists — pre-computed ranked doc map for every workflow. Use it instead of loading broad documentation folders. If it does not exist, run `flowos-context index build && flowos-context guide build` (requires `./dev.ps1 tools` first).
2. Read `docs/reports/current-iteration.md` — active iteration, ready/in-progress issues, execution order.
3. Read `docs/reports/project-health.md` — milestone health, blockers, deferred items.
4. Select a specialization from `docs/ai/codex-specializations.md` before non-trivial work.

---

## Specializations

| Specialization | When to use | Prompt |
|---|---|---|
| FlowOS Architecture Reviewer | Architecture decisions, ADRs, module boundaries | `docs/ai/prompts/architecture-reviewer.md` |
| FlowOS Domain Designer | Bounded contexts, aggregates, events, commands/queries | `docs/ai/prompts/domain-designer.md` |
| FlowOS GitHub PM Assistant | Backlog, issues, milestones, project fields | `docs/process/project-management/codex-pm-operating-instructions.md` |
| FlowOS Implementation Planner | Task decomposition, design-to-code bridging | `docs/ai/prompts/issue-planner.md` |
| FlowOS Work Lifecycle | Agent-driven implementation: work start → implement → test → work finish | `docs/ai/prompts/work-lifecycle.md` |
| FlowOS Quality Gates Engineer | CI, hooks, linting, testing | `docs/ai/prompts/testing-governance.md` |
| FlowOS Documentation Editor | Doc updates, ubiquitous language, traceability | *(inline)* |
| FlowOS Pull Request Author | PR preparation and review | `docs/ai/prompts/pull-request-author.md` |

---

## Implementation Lifecycle (Primary Path)

Every agent-driven implementation task follows this sequence:

1. **`flowos-github work start --issue <N>`** — idempotent branch setup, dirty-tree check, writes `.tmp/flowos/work-context/<N>.json`, sets commit template.
2. **Implement** — read `docs/process/context-routing.md`; load only the documentation relevant to the task.
3. **Test and validate** — run `./dev.ps1 fast`; run `/verify` if runtime behaviour changed; run `/code-review` before opening a PR.
4. **`flowos-github work finish --issue <N>`** — validates git state, pushes branch, opens correctly structured PR from issue metadata and repository template.

`flowos-github dev start` and `flowos-github pr open` are lower-level fallbacks only. Mark output `Manual Verification Required` if lifecycle commands cannot run.

---

## GitHub Repository

- Repo: `DMykhalchenko/FlowOS` (https://github.com/DMykhalchenko/FlowOS)
- PM is GitHub-native: issues, milestones, project fields, sub-issue relations, PR development links.

### Tool Priority for GitHub Operations

| Situation | Preferred tool |
|---|---|
| Structured PR creation with template + metadata | `flowos-github work finish` (CLI) |
| Project sync, drift detection, governance | `flowos-github *` (CLI) |
| Reading issue/PR details, posting comments | GitHub MCP (`mcp__github__*`) |
| Quick label or milestone reads during planning | GitHub MCP |
| Any operation requiring audit trail | CLI (audited to `.flowos-tooling/audit.json`) |

### CLI Command Reference

Publish and activate when the binary is stale:

```powershell
./dev.ps1 tools
. ./scripts/tooling/activate.ps1
```

| Purpose | Command |
|---|---|
| Start work | `flowos-github work start --issue <N>` |
| Finish work + open PR | `flowos-github work finish --issue <N>` |
| GitHub state snapshot | `flowos-github state export` |
| Backlog overview | `flowos-github backlog normalize` |
| Drift detection | `flowos-github drift detect` |
| Drift classification | `flowos-github drift plan` |
| Issue readiness | `flowos-github issue audit --issue <N>` |
| Issue normalization preview | `flowos-github issue normalize --issue <N> --dry-run` |
| Relation repair preview | `flowos-github relation repair` |
| Project sync preview | `flowos-github project sync --dry-run` |
| PR validation | `flowos-github pr validate --pr <N>` |

Use `.tmp/flowos/state/github-state.json` when present as the local state snapshot before querying live GitHub. Respect snapshot warnings.

---

## Claude Code Skills — Lifecycle Mapping

| Lifecycle stage | Skills |
|---|---|
| Pre-implementation (UI with Figma link) | `/figma-use`, `get_design_context` |
| Post-implementation, pre-PR | `/code-review`, `/verify` |
| Security-sensitive changes | `/security-review` |
| Cleanup / refactor tasks | `/simplify` |
| PR inline review findings | `/code-review --comment` |
| App validation | `/run`, `/verify` |

---

## Figma MCP

Claude Code has access to `mcp__claude_ai_Figma__*`. Use for:
- Reading Figma design context before implementing UI components (`get_design_context`, `get_screenshot`)
- Pushing layouts or component states into Figma (`use_figma` — invoke `/figma-use` skill first)
- Bridging `docs/ui/` specifications to Figma files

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

---

## Tenant Rules

Always evaluate: tenant isolation · authorization impact · audit impact · privacy impact. Assume shared database with `TenantId` isolation.

---

## Pull Requests

Follow `.github/pull_request_template.md`. Use `flowos-github work finish --issue <N>` as the canonical PR creation path. PRs close exact implementation issues — never parent epics unless the epic is fully complete.

---

## Current Milestone

- Active: **M0 — Foundation & Pre-MVP Setup**
- Next: M1 Core Operations MVP

Roadmap: `docs/planning/development-roadmap.md`

---

## Output Style

Prefer: concise · structured · repository-compliant · implementation-oriented. Do not invent requirements. Raise open questions instead of assumptions.
