---
name: flowos-tooling
description: FlowOS CLI reference for flowos-github and flowos-context — the full command table, --report-out schema, delivery & iteration planning, daemon-maintained artifacts, local-state files, and the config-files source-of-truth for GitHub automation. Load when running flowos-github / flowos-context commands or planning iterations and releases.
---

# FlowOS Tooling Reference — `flowos-github` / `flowos-context`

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
| Deployment (`deploy version|build|run|backup`) | See the `flowos-deploy` skill |
| Interactive guided menu | `flowos-github menu` (interactive terminal; front-end over the commands) |

Branch naming: `<prefix>/<slug>-<issue-number>`, prefix = `task|feat|fix|chore|epic` by issue type label. Never call `gh pr create` directly — always use `work finish` or `pr open`. Full PR automation rules: `docs/process/project-management/github-pr-automation.md`.

Daemon-invoked commands (called by `flowos-github daemon` automatically; do not call manually unless debugging or recovering from downtime): `flowos-github backlog sync`, `flowos-github state export`, `flowos-github health report`, `flowos-github iteration candidates`.

## `--report-out <path>` — machine-readable execution summary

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

## Delivery and iteration planning — when to use

Use the delivery and iteration commands when you need to reason about scope, capacity, or planning — not as part of the implementation lifecycle gates. Typical workflows:

- **Before starting a new iteration:** run `state export`, then `capacity calculate` to understand available load, `capacity forecast --iterations 3` to project future bandwidth, and `iteration plan --capacity <N>` to produce a ranked candidate list.
- **To create and assign the plan in one step:** run `iteration create --snapshot <path> --capacity <N> --milestone <name> --dry-run` to preview, then `--confirm` to assign and write the manifest to `.tmp/flowos/iterations/<slug>.json`. This sets the `Target Milestone` project field — it does **not** change the GitHub issue milestone.
- **To pick the next issue to work on:** run `iteration next [--milestone <name>]` — reads the manifest, skips `In Progress`/`Done`/`Blocked`/`Cancelled` issues, and prints the highest-priority remaining issue with a `work start` hint. Use `--json` for machine output.
- **Release readiness:** run `release evaluate --snapshot <path> --milestone <name>` before closing a milestone. Pass `--drift <path>` (output of `drift detect --json-out`) to include governance drift errors as warnings. Exit code 1 = NotReady (blocking gates failed); exit code 0 = Ready or NeedsReview.
- **Snapshot dependency:** all `capacity`, `iteration`, and `release` commands require a saved snapshot from `state export`. Always export a fresh snapshot before planning. Pass `--project "FlowOS Roadmap"` to include project field data (Size, Readiness, Target Milestone).
- **Capacity units:** size points (XS=1 S=2 M=3 L=5 XL=8). Missing size defaults to M=3 with a warning.

## Daemon-maintained artifacts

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

## Local state and context index

- **Context guide** — `.tmp/flowos/context-index/flowos-context-guide.md`, read at the start of every implementation session. Rebuilt by the pre-commit hook on every commit and validated in CI; current on `main`.
- **Work context** — `.tmp/flowos/work-context/<N>.json`, read at the start of implementation for issue #N instead of re-fetching from GitHub.
- **GitHub state snapshot** — `.tmp/flowos/state/github-state.json`, used before querying live GitHub. Respect its `warnings`: project item, pull request, and native sub-issue data are incomplete only when the snapshot reports that specific partial-export warning. Body-mirror parent relations are fallback evidence only; GitHub Relations/Sub-issues remain canonical.

## Issue and PR field tables

Issue requirements — every issue needs a `type:*` label, `priority:P*` label, milestone, and (for Feature/Task/Bug) a parent relation:

| Type | Additional required fields |
|------|---------------------------|
| Epic | `Trace Scope:`, `Coverage Goal:` |
| Feature | `Parent relation: #N`, `Trace IDs:`, `Invariants Covered:`, `Events Affected:` |
| Task | `Parent relation: #N`, `Trace IDs:`, `Command/Query Scope:` |
| Bug | `severity:S*` label, `Regression Test Needed:` |

PR requirements (enforced by `flowos-github pr validate`): required body sections `## Summary`, `## Related Issues`, `## Scope / Impact`, `## Validation`, `## Traceability`, `## Notes`; a `Trace IDs:` line under Traceability; a `Commands run / reason not run:` line under Validation; and a `Closes #N` or `Related: #N` reference. Use `flowos-github work finish` / `pr open` to generate a correctly structured body.

## Config files — source of truth for automation

| Artifact | Owner | Purpose |
|----------|-------|---------|
| `tools/FlowOS.Tools.GitHub/Defaults/*.cs` | Tool code | Canonical label taxonomy, milestone roadmap, project field schema |
| `scripts/github/flowos-github.config.json` | Repo config | CLI defaults (owner, repo, project) |
| `scripts/github/backlog-map.flowos.json` | Bootstrap seed only | One-time parent/child hierarchy seed; native relations canonical after seeding |
| `.github/pull_request_template.md` | Repo config | PR body contract |
| `.github/ISSUE_TEMPLATE/*.yml` | Repo config | Required fields per issue type |

`scripts/github/label-taxonomy.flowos.json`, `milestones.flowos.json`, and `project-fields.flowos.json` are optional override shims only — the tool uses embedded defaults when they are absent.
