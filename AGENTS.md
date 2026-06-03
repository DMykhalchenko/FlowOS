# AGENTS.md

## Project

FlowOS — modular .NET platform for yoga studios and wellness businesses. Single studio first, SaaS-ready from day one.

## Operating Rule

For any non-trivial AI-assisted work:

1. Read this file.
2. Consult `docs/process/context-routing.md` for command/task routing, knowledge ownership, and role/team context.
3. Read only the repository documentation relevant to the requested task.
4. Inspect the current implementation and repository format before proposing changes.
5. Select the appropriate specialization from `docs/ai/codex-specializations.md` when applicable.
6. Use reusable prompts from `docs/ai/prompts/` when they fit the task.

Repository documentation and current repository templates override memory, assumptions, or older instructions.

## Source-of-Truth Hierarchy

1. `docs/architecture/*`
2. `docs/domain/*`
3. `docs/process/*`
4. `.github/ISSUE_TEMPLATE/*`
5. `.github/pull_request_template.md`

`docs/README.md` is the primary documentation discovery map.

## Architecture Rules

For non-trivial domain work, identify in order:

1. Bounded context
2. Business workflow
3. Aggregate root
4. Entities and value objects
5. Domain events
6. Commands and queries
7. Typed errors
8. Tenant rules

Only then consider persistence, API, and UI.

Do not start from database tables, EF migrations, CRUD pages, DTOs, or UI forms.

## Development Rules

- Prefer modular monolith, not microservices.
- Tenant-owned data must include `TenantId` and be tenant-scoped by default.
- Cross-module business communication should prefer events, not direct coupling.
- Keep business logic out of controllers/pages/UI components.
- Keep platform billing separate from studio client payments.
- Make small, vertical, bounded changes.
- Update documentation in the same change when behavior, contracts, policies, or architecture change.
- Prefer constants over repeated literals; prefer enums for bounded state sets.
- Prefer centralized dependency/build config via `.props` / `.targets`.
- Prefer PowerShell for automation scripts.
- For PM/planning work, use `flowos-github` commands when available and report command evidence.
- Treat `scripts/github/*.json` as local source-of-truth configuration; treat GitHub as an operational projection.

## Tooling Rules

- Use `FlowOS.Tools.GitHub` (`flowos-github`) for GitHub/project/backlog automation instead of raw `gh api graphql`, plugin-specific issue mutations, or new process-heavy PowerShell scripts.
- Before starting implementation on an issue, run `flowos-github work start --issue <N>`. This creates or switches to the correct branch, writes a local work context artifact to `.tmp/flowos/work-context/<N>.json`, and sets the commit template. It is idempotent and safe to re-run.
- When implementation is complete, run `flowos-github work finish --issue <N>` to validate local Git state, push the branch, and open a correctly structured PR. If the command cannot run, fall back to `flowos-github pr open --issue <N>` and mark the path as `Manual Verification Required`.
- Raw `flowos-github dev start` and `flowos-github pr open` remain available as lower-level fallbacks but `work start` / `work finish` are the primary lifecycle commands for agent-driven implementation.
- Prefer these read-only commands before making PM conclusions: `flowos-github state export`, `flowos-github drift detect`, `flowos-github drift plan`, `flowos-github backlog normalize`, `flowos-github process audit`, and `flowos-github issue audit --issue <N>`.
- Use mutation-capable commands only after a dry-run/report review and explicit `--apply --confirm` or `--confirm` flags where the command requires them.
- Reuse thin launchers in `scripts/github` only as compatibility entry points; do not add new business logic there.
- When `.tmp/flowos/state/github-state.json` exists, use it as the local GitHub state snapshot before live GitHub queries. Respect its `warnings`: project item snapshots, pull requests, and native sub-issue relations are incomplete only when the current snapshot reports a specific partial-export warning.
- For large context selection, use `.tmp/flowos/context-index/flowos-context-guide.md` when available before loading broad documentation folders.

## Testing and Quality

- Code must be testable in isolated environments.
- Cover tenant isolation for critical tenant-scoped flows.
- Use `NSubstitute` for doubles; do not use `Moq`.
- Run relevant tests or state explicitly why they were not run.

## GitHub Work Item Rule

Before creating, updating, reviewing, or planning any Epic, Feature, Task, Bug, or PR:

- Inspect `.github/ISSUE_TEMPLATE/*`
- Inspect `.github/pull_request_template.md`
- Inspect recent issues or PRs of the same type/category
- Follow the current repository format exactly

Issue body links are not canonical hierarchy. GitHub Relations/Sub-issues are canonical.

PRs must close the exact implementation issue, not parent epics unless the epic is complete.

## Definition of Done

Source of truth: `docs/process/definition-of-done.md`

Minimum gate:

1. Build passes, or reason is stated.
2. Relevant tests added/updated and run, or reason is stated.
3. Tenant/module boundaries respected.
4. Security-sensitive behavior not weakened.
5. Related docs updated when architecture, behavior, contracts, or policies change.

## Forbidden Without Explicit Approval

Do not add: ABP · Kubernetes · microservices · database-per-tenant · full marketplace e-commerce · native mobile app · heavy enterprise framework · Docker-only deployment assumptions.
