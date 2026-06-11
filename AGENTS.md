# AGENTS.md

Canonical operating rules for all AI agents working in the FlowOS repository. This file is the single source of truth. Read it before doing any non-trivial work.

## Project

FlowOS — a platform for stable, sustainable human interaction, grounded in trust, intention, and personal responsibility. It gives practitioners, studios, and students tools to build real relationships based on earned reputation, not lock-in. Single studio first, SaaS-ready from day one.

**Stack:** .NET 10 · C# · PostgreSQL · EF Core · Blazor · Podman · xUnit · GitHub Projects v2.
**Architecture:** Practical DDD · Modular Monolith · Tenant-Aware SaaS · CQRS (pragmatic) · Domain Events. Each business module is independently bounded and must not reference sibling modules directly.

## Authority and File Map

- **`AGENTS.md`** (this file) — authoritative rule source, checked into the repo. When any instruction conflicts, this file wins.
- **`CLAUDE.md`** — the Claude Code entry point. It imports this file via `@AGENTS.md` and adds only Claude-Code-specific layers (subagents, skills, MCP servers, session memory). It does not restate these rules.
- **`.claude/agents/*.md`** — Claude Code subagents (the former "specializations"). See [Subagents](#subagents).

Source-of-truth hierarchy for repository knowledge:

1. `docs/architecture/*`
2. `docs/domain/*`
3. `docs/process/*`
4. `.github/ISSUE_TEMPLATE/*`
5. `.github/pull_request_template.md`

`docs/README.md` is the documentation discovery map. `docs/process/context-routing.md` defines knowledge ownership and command/task routing. Repository documentation and current templates override memory, assumptions, or older instructions. Raise open questions instead of inventing requirements.

## Daemon Artifacts

The `flowos-github daemon` process keeps the following files fresh. Read them at the start of every implementation or PM session instead of querying GitHub directly.

| File | Updated | Contents |
|------|---------|----------|
| `.tmp/flowos/state/github-state.json` | Daily | Full GitHub state snapshot: issues, PRs, labels, milestones, Project v2 fields. Feed to `capacity`, `iteration`, `release` commands. |
| `.tmp/flowos/context-index/flowos-context-guide.md` | Daily + every commit | Ranked doc map for every workflow. Load rank-1 files for the relevant workflow. |
| `docs/reports/project-health.md` | Weekly (Monday) | Open epics, feature/task breakdown, governance health, blocking gaps. |
| `docs/reports/current-iteration.md` | Weekly (Monday) | Candidate issues for the current iteration, capacity estimate, recommended next actions. |
| `docs/reports/release-readiness.md` | On demand (`flowos-github release evaluate`) | Gate status for the active milestone. |
| `.tmp/flowos/daemon-state.json` | Every poll tick | Daemon cursor and last-run timestamps. Read to understand data freshness. |

**Staleness rule:** if `daemon-state.json` shows `last_state_export` older than 48 hours, run `flowos-github state export` manually before using snapshot-dependent commands.

## How to Start Any Task

For any non-trivial AI-assisted work:

1. **Read `.tmp/flowos/context-index/flowos-context-guide.md`** — a pre-computed, ranked doc map for every workflow. Load the rank-1 files for the relevant workflow instead of loading broad folders. If the file is missing, run `flowos-context index build && flowos-context guide build` (requires `./dev.ps1 tools` first). Use `docs/README.md` to find a specific doc by area. See also [Daemon Artifacts](#daemon-artifacts) for pre-computed context files kept fresh by the daemon.
2. Read this file.
3. Consult `docs/process/context-routing.md` for command/task routing and knowledge ownership.
4. Read only the repository documentation relevant to the requested task.
5. Inspect the current implementation and repository format before proposing changes.
6. Delegate to the appropriate subagent in `.claude/agents/` when one fits (see [Subagents](#subagents)).

## Architecture Rules

For non-trivial domain work, identify in order:

1. Bounded context
2. Business workflow
3. Aggregate root
4. Entities and value objects
5. Commands and queries
6. Domain events
7. Invariants and typed errors
8. Tenant rules

Only then consider persistence, API, and UI. Do not start from database tables, EF migrations, CRUD pages, DTOs, or UI forms.

Layering: Domain → Application → Infrastructure → UI.

- `src/BuildingBlocks/` — shared kernel. Only primitives, `TenantId`, and cross-cutting contracts. No business logic.
- `src/Modules/<Name>/` — one bounded context per module, split into Domain / Application / Infrastructure.
- `src/Web/` — composition root and host. No business logic.
- Domain layer has zero infrastructure dependencies. Application orchestrates; domain decides.
- Aggregate roots raise domain events via a `DomainEvents` collection; infrastructure dispatches them after persistence.
- Value objects are immutable. Aggregates enforce all invariants; the application layer must not bypass domain logic.

## Development Rules

- Make only high-confidence changes. When uncertain about a module boundary or domain invariant, ask rather than guess.
- Never reference one module's internals from another. Cross-module communication goes through domain events or explicit contracts only.
- Every entity and aggregate must implement `ITenantOwned` — tenancy is a hard invariant across all modules. Tenant-owned data is tenant-scoped by default (shared database with `TenantId` isolation).
- Domain errors are signalled via `InvalidOperationException` with a dot-namespaced message key (e.g. `"booking.class_is_full"`). Never throw generic exceptions from domain logic.
- Never add business logic to infrastructure, application, or UI layers that belongs in the domain.
- Keep platform billing separate from studio client payments.
- Make small, vertical, bounded changes. Do not add features, abstractions, or error handling beyond what the task requires.
- Never commit commented-out code. Delete it.
- Update documentation in the same change when behaviour, contracts, policies, or architecture change.
- Prefer constants over repeated literals; enums for bounded state sets. Prefer centralized dependency/build config via `.props` / `.targets`. Prefer PowerShell for automation scripts.

## Code Conventions

- File-scoped namespace declarations. One type per file.
- Use `is null` / `is not null` instead of `== null` / `!= null`.
- Declare variables non-nullable. Check for `null` only at system boundaries (user input, external APIs). Trust the C# null annotations — do not add null checks the type system makes redundant.
- Prefer `readonly record struct` for value objects, `sealed record` for domain events.
- `private` fields before constructors. `public` members after constructors.
- Pattern matching and switch expressions over chains of `if`/`else if`.
- Use `nameof` instead of string literals when referring to member names.
- Apply `.editorconfig` formatting. `dotnet format` enforces it — the CI `format` step blocks the build if violated.

## Code Comments

- Default: no comments. A well-named type or method is self-documenting.
- Do comment: hidden constraints, concurrency hazards, workarounds for upstream bugs, non-obvious invariants, and intentional deviations from the obvious approach.
- For an external-bug workaround, include `// Workaround: <description> — remove when <condition>` with an issue link.
- Do not restate what the code does.

## Build

```sh
# Fast check — build + unit tests (the pre-commit hook runs this automatically)
./dev.ps1 fast

# Full CI — build + unit tests + coverage XML + format check (the pre-push hook runs this)
./dev.ps1 ci

# Unit tests only, with Coverlet XML + HTML report (artifacts/coverage-report/)
./dev.ps1 coverage

# Full integration run — unit tests + container tests (RequiresContainer) + merged coverage report
# Requires Podman or Docker daemon running locally. Run before opening a PR that touches container-tested code.
./dev.ps1 integration

# Build the GitHub automation tool only
dotnet build tools/FlowOS.Tools.GitHub/FlowOS.Tools.GitHub.csproj -c Debug --nologo
dotnet test  tools/FlowOS.Tools.GitHub.Tests/FlowOS.Tools.GitHub.Tests.csproj -c Debug --nologo
```

Coverage HTML report is written to `artifacts/coverage-report/index.html`. `reportgenerator` must be installed first — `./dev.ps1 setup` handles this.

If the pre-commit hook fails, fix the issue — never use `--no-verify`. Do not run `./dev.ps1 fast` separately just before committing; the hook does it, and a build-stamp cache skips duplicate runs (see [Implementation Lifecycle](#implementation-lifecycle)).

## Testing and Quality

- Tests live in `tests/Unit/<Module>/` (domain unit) and `tests/Integration/<Module>/` (integration). Architecture tests live in `tests/Architecture/` and enforce module boundaries — run them when adding new project references.
- Use xUnit. Test class names: `<AggregateOrService>Tests`. Method names describe the scenario: `MarkPresent_IsIdempotentOnRepeat`.
- Domain unit tests must be synchronous when possible. Do not use mocking frameworks — test domain logic through real aggregates. Where a double is genuinely required, use `NSubstitute`; never `Moq`.
- Do not emit `// Arrange` / `// Act` / `// Assert` comments.
- Every new domain behaviour must have a unit test before the PR is opened. Cover tenant isolation for critical tenant-scoped flows.
- Never leave a newly added test commented out or `[Skip]`-ed without a tracking issue.
- Run relevant tests or state explicitly why they were not run.
- Tests that require a running container (e.g. Testcontainers/PostgreSQL) must carry `[Trait("Category", "RequiresContainer")]`. They are excluded from `fast` and `ci` gates and run only via `./dev.ps1 integration`. Do not add this trait to in-memory domain or application tests — those belong in the standard unit/integration test projects and must run in every gate.

## Implementation Lifecycle

Every agent-driven implementation task follows this sequence:

1. **`flowos-github work start --issue <N>`** — creates or switches to the correct branch idempotently, detects dirty working trees, writes `.tmp/flowos/work-context/<N>.json` (issue body, project fields, relations, comments), and sets the commit template.
2. **Implement** — read `docs/process/context-routing.md`; load only the documentation relevant to the task. Respect the [Architecture Rules](#architecture-rules) order.
3. **Review** — run `/code-review` before committing; run `/security-review` for security-sensitive changes; run `/verify` if runtime behaviour changed. Resolve findings.
4. **Commit** — stage and commit. The pre-commit hook runs `./dev.ps1 fast` as the gate.
5. **`flowos-github work finish --issue <N>`** — validates a clean working tree, pushes the branch (pre-push CI gate is suppressed — tests run async), opens the PR, then launches `ci test --coverage --comment` in the background. Tests post a coverage comment to the PR when complete. Do not push manually before `work finish`.

`flowos-github dev start` and `flowos-github pr open` are lower-level fallbacks. Use them only when `work start`/`work finish` cannot run, and mark the output `Manual Verification Required`.

### Hard blockers (implementation cannot proceed)

- Issue does not exist, or status is not `Ready` / `In Progress`.
- Missing milestone (without explicit `no-milestone` justification).
- Missing parent relation for Feature/Task.
- Missing Trace IDs (without explicit `N/A`).
- Missing acceptance criteria or test expectations.

### Build-stamp cache — avoiding duplicate runs

`dev.ps1` writes a stamp after each successful `fast`/`ci` run:

- `fast` stamp — keyed on the staged tree hash (`git write-tree`), consumed by the pre-commit hook.
- `ci` stamp — keyed on the HEAD commit hash, consumed by the pre-push hook.

If the same tree/commit was already built and tested, the hook skips the redundant run. The stamp invalidates automatically when staged content or HEAD changes. Consequence: commit immediately after implementation is complete; the hook is the gate.

The `integration` stage does not write a stamp — it is a developer convenience and is never a hook gate. To run container tests before push, set `FLOWOS_HOOK_INTEGRATION=1`; the pre-push hook will run `./dev.ps1 integration` instead of `./dev.ps1 ci` when this variable is set.

## Subagents

Claude Code subagents live in `.claude/agents/` and replace the former Codex "specializations". Delegate to them for substantive, well-scoped work; do not invoke them for one-off lookups.

| Subagent | Use for |
|----------|---------|
| `flowos-architecture-reviewer` | Architecture review: module boundaries, ADRs, tenant strategy, persistence, eventing, architecture PRs |
| `flowos-domain-designer` | Domain design: bounded contexts, aggregates, invariants, commands/queries, events, ubiquitous language |
| `flowos-issue-planner` | Decomposing work into well-formed Epics/Features/Tasks/Bugs per templates and traceability rules |
| `flowos-testing-reviewer` | Test strategy and coverage review, quality-gate compliance, tenant-isolation tests |
| `flowos-pr-author` | Drafting a PR body that follows the template with validated linkage and traceability |
| `flowos-pr-reviewer` | Reviewing a PR against repository rules, traceability, and DoD |

Which subagent fits a given issue is driven by its `Owner Role` — see the [Owner Role → subagent](docs/process/context-routing.md#owner-role--subagent) table in `context-routing.md` (Owner Role is inferred from the `domain:*` label).

`docs/ai/prompts/practitioner-first-design-context.md` remains a reusable design-context prompt for UI work.

## Tooling

### CLI — `flowos-github` and `flowos-context`

`FlowOS.Tools.GitHub` (`tools/`) is the single source of all GitHub and process automation. Workflows are thin runners that call CLI commands. Never add inline JavaScript, PowerShell, or raw `gh api graphql` for process logic.

Publish and activate when the binary is stale or newly built:

```powershell
./dev.ps1 tools
. ./scripts/tooling/activate.ps1   # adds .flowos-tooling/bin/ to PATH for the session
```

Config defaults (owner, repo, project, file paths) live in `scripts/github/flowos-github.config.json`; override via `FLOWOS_REPO_OWNER`, `FLOWOS_REPO_NAME`, `FLOWOS_PROJECT_NODE_ID`, `FLOWOS_PROJECT_TITLE`.

| Purpose | Command |
|---------|---------|
| Start work on an issue | `flowos-github work start --issue <N>` |
| Finish work and open PR | `flowos-github work finish --issue <N>` |
| Create an issue (validated, audited; auto-injects a `## Related docs` section from `domain:*` + title) | `flowos-github issue create --title <t> --label type:* --label priority:P* --label domain:* --milestone <m> --confirm` |
| GitHub state snapshot (read-only) | `flowos-github state export` |
| Backlog/governance overview | `flowos-github backlog normalize` |
| Drift detection / classification | `flowos-github drift detect` · `flowos-github drift plan` |
| Issue readiness / normalization preview | `flowos-github issue audit --issue <N>` · `flowos-github issue normalize --issue <N> --dry-run` |
| Relation repair preview | `flowos-github relation repair` |
| Project sync preview | `flowos-github project sync --dry-run` |
| PR validation / evidence | `flowos-github pr validate --pr <N>` · `flowos-github pr evidence --pr <N> --out <path>` |
| Delivery capacity (from snapshot) | `flowos-github capacity calculate --snapshot <path>` · `flowos-github capacity forecast --snapshot <path> --iterations <N>` |
| Iteration planning (from snapshot) | `flowos-github iteration candidates --snapshot <path>` · `flowos-github iteration plan --snapshot <path> --capacity <N>` · `flowos-github iteration assign --snapshot <path> --capacity <N> --milestone <name> [--confirm]` · `flowos-github iteration create --snapshot <path> --capacity <N> --milestone <name> [--dry-run \| --confirm]` |
| Next iteration issue | `flowos-github iteration next [--milestone <name>] [--snapshot <path>] [--json]` → pipe output into `work start --issue <N>` |
| Release readiness evaluation | `flowos-github release evaluate --snapshot <path> --milestone <name> [--drift <path>] [--out <path>]` |
| Image version (git-derived) | `flowos-github deploy version [--format text\|json]` |
| Build + push the OCI image to GHCR (dev/CI host) | `flowos-github deploy build [--no-push] [--dry-run]` |
| Deploy to a VPS environment (pull-based) | `flowos-github deploy run --env <staging\|production> [--image-digest <sha256:…>] [--dry-run] [--skip-backup]` |
| Backup Postgres → R2 (nightly cron) | `flowos-github deploy backup --env <staging\|production> [--keep <N>] [--dry-run]` |
| Interactive guided menu | `flowos-github menu` (interactive terminal; front-end over the commands) |

#### `--report-out <path>` — machine-readable execution summary

The following commands accept an optional `--report-out <path>` flag that writes a JSON execution summary alongside normal stdout. Use it in automated pipelines (daemon jobs, CI, remote agents) to collect structured results without parsing console output.

Commands that support `--report-out`: `work start`, `work finish`, `backlog sync`, `backlog normalize`, `drift detect`, `issue audit`, `issue normalize`, `pr validate`, `state export`.

Schema (camelCase JSON):

```json
{
  "command": "backlog sync",
  "startedAt": "2026-01-01T05:00:00Z",
  "durationMs": 1234,
  "exitCode": 0,
  "processed": 42,
  "warnings": 0,
  "errors": 0,
  "findings": [
    { "severity": "Error", "code": "SYNC_ERR", "target": "#123", "message": "sync failed" }
  ],
  "outputArtifacts": [".tmp/flowos/state/github-state.json"]
}
```

Exit codes: `0` = success, `1` = tool/runtime failure, `2` = findings remain (drift errors, audit violations, sync failures).

#### Deployment — `flowos-github deploy *` (local, no GitHub Actions)

Deployment is **tool-driven, not GitHub Actions** — there are no `.github/workflows/`. Per ADR-0008
(§3/§4), the image is **built off-prod and pushed to GHCR** — a **single package**,
`ghcr.io/dmykhalchenko/flowos-web`, shared by all environments (staging/production differ by tag or
digest only, never by a separate image). The VPS **only pulls** that image (by tag, or by digest for
promotion) and runs the app/DB via Podman Compose (`compose.staging.yaml` / `compose.prod.yaml`)
behind a Cloudflare Tunnel (no inbound ports). `deploy build` runs on the dev/CI host and needs a
GHCR **push** token; `deploy run` runs on the VPS and needs **pull** access — the VPS never builds:

- `deploy version` — git-derived image version (exact clean semver tag → `X.Y.Z` + `sha-<short>` + `latest`; else `…-dev[.<ahead>]+<sha>` → `sha-<short>` + `dev`).
- `deploy build` — `podman build` (version build-arg + OCI labels) then `podman push` the tags to the single GHCR package; `--no-push` for offline/local builds.
- `deploy run --env <staging|production>` — `podman pull` (by tag, or `--image-digest <sha256:…>` to promote the exact staging image by digest) → `pg_dump` backup → bring up (migrations apply on web start via `FLOWOS_APPLY_MIGRATIONS=true`) → health-verify → release record. The VPS never builds. Production requires a clean release tag **or** a promoted `--image-digest`.
- `deploy backup --env <staging|production>` — `pg_dump` → Cloudflare R2 (when `R2_*` is set; local-only otherwise) + retention prune (`--keep`, default 14). For nightly host cron. Restore runbook in `deployment.md`.

Never add a GitHub Actions workflow for build/deploy; extend these tool commands instead. Operational
detail: `docs/architecture/deployment.md` (runbook) and `docs/architecture/cd-spec.md` (pipeline).

#### Delivery and iteration planning — when to use

Use the delivery and iteration commands when you need to reason about scope, capacity, or planning — not as part of the implementation lifecycle gates. Typical workflows:

- **Before starting a new iteration:** run `state export`, then `capacity calculate` to understand available load, `capacity forecast --iterations 3` to project future bandwidth, and `iteration plan --capacity <N>` to produce a ranked candidate list.
- **To create and assign the plan in one step:** run `iteration create --snapshot <path> --capacity <N> --milestone <name> --dry-run` to preview, then `--confirm` to assign and write the manifest to `.tmp/flowos/iterations/<slug>.json`. This sets the `Target Milestone` project field — it does **not** change the GitHub issue milestone.
- **To pick the next issue to work on:** run `iteration next [--milestone <name>]` — reads the manifest, skips `In Progress`/`Done`/`Blocked`/`Cancelled` issues, and prints the highest-priority remaining issue with a `work start` hint. Use `--json` for machine output.
- **Release readiness:** run `release evaluate --snapshot <path> --milestone <name>` before closing a milestone. Pass `--drift <path>` (output of `drift detect --json-out`) to include governance drift errors as warnings. Exit code 1 = NotReady (blocking gates failed); exit code 0 = Ready or NeedsReview.
- **Snapshot dependency:** all `capacity`, `iteration`, and `release` commands require a saved snapshot from `state export`. Always export a fresh snapshot before planning. Pass `--project "FlowOS Roadmap"` to include project field data (Size, Readiness, Target Milestone).
- **Capacity units:** size points (XS=1 S=2 M=3 L=5 XL=8). Missing size defaults to M=3 with a warning.

Branch naming: `<prefix>/<slug>-<issue-number>`, prefix = `task|feat|fix|chore|epic` by issue type label. Never call `gh pr create` directly — always use `work finish` or `pr open`. Full PR automation rules: `docs/process/project-management/github-pr-automation.md`.

Daemon-invoked commands (called by `flowos-github daemon` automatically; do not call manually unless debugging or recovering from downtime): `flowos-github backlog sync`, `flowos-github state export`, `flowos-github health report`, `flowos-github iteration candidates`.

### GitHub access — route by operation type

A GitHub MCP server (`mcp__github__*`) is available in this environment alongside the `gh` CLI and `flowos-github`. Choose the access path by **operation type**, not by a single mandated source:

- **Read** (issue/PR details, labels, milestones, comments, searches) — use `flowos-github` where it provides the read; for reads the tool does not cover, use `gh api` and/or `mcp__github__*` read tools (`issue_read`, `pull_request_read`, `list_*`, `search_*`).
- **Create** (issues, PRs, branches, labels) — **`flowos-github` only.** Creation stays on the single audited writer so GitHub remains a projection of `scripts/github/*` and the tool Defaults. Do **not** create via `gh` or `mcp__github__*` write tools. If a needed create capability is missing from the tool, **add it to `flowos-github`** rather than bypassing. (Branch/PR creation is already covered by `work start` / `work finish` / `pr open`.)
- **Update** of existing items (status, labels, fields, comments, close, edit PR) — any source is acceptable: `gh`, `mcp__github__*`, or `flowos-github`. Batch `flowos-github` mutations still follow the [Mutation safety rules](#mutation-safety-rules) (dry-run + `--confirm`).

### MCP servers

The Claude Code session exposes a GitHub MCP server (`mcp__github__*`) and connectors such as Figma (`mcp__claude_ai_Figma__*`), Gmail, Google Calendar, Google Drive, and Notion.

- **GitHub** (`mcp__github__*`) — project-relevant for **reads and updates** per [GitHub access — route by operation type](#github-access--route-by-operation-type). Never use its write tools for **creation** — creates go through `flowos-github`.
- **Figma** (`mcp__claude_ai_Figma__*`) — project-relevant for design-linked UI work (`get_design_context`, `get_screenshot` before implementing; `use_figma` to push layouts, invoking the `/figma-use` skill first).
- Gmail, Google Calendar, Google Drive, Notion may appear but are not project-relevant.

MCP mutations follow the same safety rules as CLI mutations.

### Local state and context index

- **Context guide** — `.tmp/flowos/context-index/flowos-context-guide.md`, read at the start of every implementation session. Rebuilt by the pre-commit hook on every commit and validated in CI; current on `main`.
- **Work context** — `.tmp/flowos/work-context/<N>.json`, read at the start of implementation for issue #N instead of re-fetching from GitHub.
- **GitHub state snapshot** — `.tmp/flowos/state/github-state.json`, used before querying live GitHub. Respect its `warnings`: project item, pull request, and native sub-issue data are incomplete only when the snapshot reports that specific partial-export warning. Body-mirror parent relations are fallback evidence only; GitHub Relations/Sub-issues remain canonical.

## GitHub Issue and PR Workflow

GitHub is a **projection** of the config files in `scripts/github/*` and `tools/FlowOS.Tools.GitHub/Defaults/*.cs`. Never treat GitHub as the source of truth. Issue body links are not canonical hierarchy — GitHub Relations/Sub-issues are. PRs close the exact implementation issue, never parent epics unless the epic is complete.

Before creating, updating, reviewing, or planning any Epic/Feature/Task/Bug/PR: inspect `.github/ISSUE_TEMPLATE/*`, `.github/pull_request_template.md`, and recent issues/PRs of the same type, then follow the current format exactly.

### Issue requirements

All issues need a `type:*` label, `priority:P*` label, milestone, and (for Feature/Task/Bug) a parent relation.

| Type | Additional required fields |
|------|---------------------------|
| Epic | `Trace Scope:`, `Coverage Goal:` |
| Feature | `Parent relation: #N`, `Trace IDs:`, `Invariants Covered:`, `Events Affected:` |
| Task | `Parent relation: #N`, `Trace IDs:`, `Command/Query Scope:` |
| Bug | `severity:S*` label, `Regression Test Needed:` |

### PR requirements (enforced by `flowos-github pr validate`)

Required body sections (from `.github/pull_request_template.md`): `## Summary`, `## Related Issues`, `## Scope / Impact`, `## Validation`, `## Traceability`, `## Notes`; a `Trace IDs:` line under Traceability; a `Commands run / reason not run:` line under Validation; and a `Closes #N` or `Related: #N` reference. Use `flowos-github work finish` / `pr open` to generate a correctly structured body.

### Config files — source of truth for automation

| Artifact | Owner | Purpose |
|----------|-------|---------|
| `tools/FlowOS.Tools.GitHub/Defaults/*.cs` | Tool code | Canonical label taxonomy, milestone roadmap, project field schema |
| `scripts/github/flowos-github.config.json` | Repo config | CLI defaults (owner, repo, project) |
| `scripts/github/backlog-map.flowos.json` | Bootstrap seed only | One-time parent/child hierarchy seed; native relations canonical after seeding |
| `.github/pull_request_template.md` | Repo config | PR body contract |
| `.github/ISSUE_TEMPLATE/*.yml` | Repo config | Required fields per issue type |

`scripts/github/label-taxonomy.flowos.json`, `milestones.flowos.json`, and `project-fields.flowos.json` are optional override shims only — the tool uses embedded defaults when they are absent.

### Mutation safety rules

Every CLI finding is classified `SafeToApply` (deterministic, reversible — auto-applied), `RequiresConfirm` (safe but consequential — only with `--confirm`), or `ManualOnly` (human judgment — never auto-applied, reported only). Exit codes: `0` clean, `1` tool error, `2` findings remain.

1. Never mutate GitHub without an explicit dry-run review followed by `--apply --confirm` (or `--confirm`).
2. The daemon's `ScheduledReportService` may only call read and report operations. Mutation commands require explicit `--apply --confirm` via CLI.
3. `ManualOnly` findings are surfaced and stopped on — never auto-applied.
4. Destructive operations (label/issue deletion) require a dedicated PR with zero-usage evidence.
5. All auto-applied mutations are audited to `.flowos-tooling/audit.json`.

## Definition of Done

Source of truth: `docs/process/definition-of-done.md`. Minimum gate:

1. Build passes, or the reason is stated.
2. Relevant tests added/updated and run, or the reason is stated.
3. Tenant/module boundaries respected.
4. Security-sensitive behaviour not weakened.
5. Related docs updated when architecture, behaviour, contracts, or policies change.

## Forbidden Without Explicit Approval

Do not add: ABP · Kubernetes · microservices · database-per-tenant · full marketplace e-commerce · native mobile app · heavy enterprise framework · Docker-only deployment assumptions.

## Current Roadmap

- Active milestone: **M5 — Practitioner Platform** (open). M4 — SaaS Hardening is the other open milestone; M0–M3 are closed.
- Roadmap: `docs/planning/development-roadmap.md`. Verify current milestone state with `gh api repos/:owner/:repo/milestones` or `flowos-github state export` rather than trusting a hardcoded value.
