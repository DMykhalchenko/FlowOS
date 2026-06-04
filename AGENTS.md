# AGENTS.md

## Project

FlowOS — modular .NET platform for yoga studios and wellness businesses. Single studio first, SaaS-ready from day one.

## Relationship Between This File and `docs/ai/claude-project-instructions.md`

`AGENTS.md` is the **in-repo entry point** for all agents. It is the authoritative rule source and is checked into the repository. Every agent must read it first.

`docs/ai/claude-project-instructions.md` contains **session bootstrap context** for Claude Code (pasted into Project Settings). It extends `AGENTS.md` with specialization routing and PM command mapping. When the two conflict, `AGENTS.md` wins.

## Operating Rule

For any non-trivial AI-assisted work:

1. **Read `.tmp/flowos/context-index/flowos-context-guide.md`** — pre-computed ranked doc map for every workflow. Use it to identify the canonical files for the task instead of loading broad folders. If the file does not exist, run `flowos-context index build && flowos-context guide build` (requires `./dev.ps1 tools` first). Use `docs/README.md` as the full file listing when you need to find a specific doc by area.
2. Read this file.
3. Consult `docs/process/context-routing.md` for command/task routing, knowledge ownership, and role/team context.
4. Read only the repository documentation relevant to the requested task.
5. Inspect the current implementation and repository format before proposing changes.
6. Select the appropriate specialization from `docs/ai/codex-specializations.md` when applicable.
7. Use reusable prompts from `docs/ai/prompts/` when they fit the task.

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

## Implementation Lifecycle (Primary Path)

Every agent-driven implementation task follows this sequence:

1. **`flowos-github work start --issue <N>`** — creates or switches to the correct branch idempotently, detects dirty working trees, writes `.tmp/flowos/work-context/<N>.json` with issue body, project fields, relations, and comments, sets the commit template.
2. **Implement** — read `docs/process/context-routing.md` for context routing; use only the documentation relevant to the task.
3. **Run `/code-review`** before committing. For security-sensitive changes run `/security-review`.
4. **Commit** — stage changes and commit. The pre-commit hook runs `./dev.ps1 fast` as the gate. **Do not run `./dev.ps1 fast` separately before committing** — the hook does it, and duplicate runs are automatically skipped via build stamp cache (see below).
5. **`flowos-github work finish --issue <N>`** — validates clean working tree, pushes branch (triggering the pre-push CI gate), opens PR. Do not push manually before `work finish`.

`flowos-github dev start` and `flowos-github pr open` remain available as lower-level fallbacks. Use them only when `work start`/`work finish` cannot run, and mark the output `Manual Verification Required`.

### Build Stamp Cache — Avoiding Duplicate Runs

`dev.ps1` writes a stamp file after each successful `fast` or `ci` run:
- `fast` stamp: keyed on the current staged tree hash (`git write-tree`) — consumed by the pre-commit hook
- `ci` stamp: keyed on the current HEAD commit hash — consumed by the pre-push hook

If the same tree/commit was already built and tested, the hook skips the redundant run and prints a "stamp found" message. The stamp is invalidated automatically when staged content or HEAD changes.

**Consequence for agents:** commit immediately after implementation is complete. If you run `./dev.ps1 fast` explicitly (e.g., for a manual check mid-implementation), that is fine — but do not treat it as the pre-commit gate. The hook is the gate, and the stamp ensures it won't re-run the same work twice.

## Tooling Rules

### CLI (`flowos-github`)

Publish and activate when the binary is stale or newly built:

```powershell
./dev.ps1 tools
. ./scripts/tooling/activate.ps1
```

| Purpose | Command |
|---------|---------|
| Start work on an issue | `flowos-github work start --issue <N>` |
| Finish work and open PR | `flowos-github work finish --issue <N>` |
| Current GitHub state snapshot | `flowos-github state export` |
| Backlog/governance overview | `flowos-github backlog normalize` |
| Drift detection | `flowos-github drift detect` |
| Drift classification | `flowos-github drift plan` |
| Issue readiness | `flowos-github issue audit --issue <N>` |
| Issue normalization preview | `flowos-github issue normalize --issue <N> --dry-run` |
| Relation repair preview | `flowos-github relation repair` |
| Project sync preview | `flowos-github project sync --dry-run` |
| PR validation | `flowos-github pr validate --pr <N>` |
| PR evidence | `flowos-github pr evidence --pr <N> --out <path>` |

Mutation commands require a dry-run review first, then `--apply --confirm` or `--confirm`.

### GitHub MCP (`mcp__github__*`)

Claude Code in this session has direct GitHub MCP access. Prefer it for:
- Reading issue/PR details, comments, labels, milestones without publishing the CLI
- Posting issue comments (e.g., status updates, blockers)
- Quick label or milestone reads during planning

Use the CLI instead of MCP for:
- Structured PR creation with template + issue metadata (`work finish`)
- Project sync, drift detection, governance commands — these require CLI logic
- Any operation that must be audited to `.flowos-tooling/audit.json`

MCP mutations follow the same safety rules as CLI mutations: no mutations without explicit review, no scheduled workflows calling mutation MCP methods.

### Figma MCP (`mcp__claude_ai_Figma__*`)

Claude Code has access to the Figma MCP server. Use it for design-related work:
- Reading design context for UI implementation (`get_design_context`, `get_screenshot`)
- Pushing component or layout implementations into Figma (`use_figma`)
- Bridging `docs/ui/` specs to Figma files for design review

Always invoke `/figma-use` skill before calling `use_figma`. Use `get_design_context` before implementing any Figma-linked UI component.

### Claude Code Skills

Skills are invoked with `/skill-name`. Expected usage by lifecycle stage:

| Stage | Skills |
|-------|--------|
| Pre-implementation | `/figma-use` (if UI work has a Figma link) |
| Post-implementation, pre-PR | `/code-review`, `/security-review` (for security-sensitive changes), `/verify` (if runtime behaviour changed) |
| Cleanup pass | `/simplify` (optional, for refactor or cleanup tasks) |
| PR authoring | `/code-review --comment` to post inline review findings |
| App validation | `/run`, `/verify` |

Do not invoke skills for one-off lookup tasks. Reserve them for substantive lifecycle gates.

### Local State and Context Index

- **Context guide** — read `.tmp/flowos/context-index/flowos-context-guide.md` at the start of every implementation session. It contains a pre-computed, ranked doc map for every workflow. Use the rank-1 files for the relevant workflow instead of loading broad folders. The index is rebuilt by the pre-commit hook on every commit and validated in CI; it is always current on `main`.
- **Work context** — when `.tmp/flowos/work-context/<N>.json` exists, read it at the start of implementation for issue #N instead of re-fetching from GitHub.
- **GitHub state snapshot** — when `.tmp/flowos/state/github-state.json` exists, use it before querying live GitHub. Respect its `warnings`: project item snapshots, pull requests, and native sub-issue relations are incomplete only when the current snapshot reports that specific partial-export warning.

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
