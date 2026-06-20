---
name: flowos-tooling
description: FlowOS primary CLI reference for `flowos` (flowos-ops daemon) and legacy `flowos-github` / `flowos-context` — the full command table, daemon-maintained artifacts, local-state files, delivery & iteration planning, the issue/PR field tables, and the config-files source-of-truth. Load when running any flowos or flowos-github command, planning iterations and releases, or reasoning about tooling.
---

# FlowOS Tooling Reference

## Primary CLI — `flowos` (flowos-ops daemon)

The `flowos` CLI routes through the local `flowos-ops` gRPC daemon. Verify the daemon is healthy before use: `flowos status`.

Daemon setup: see `docs/process/local-tooling-environment.md` → *flowos-ops Setup*. Start the daemon with `flowos deploy start -d` or the podman run script documented there.

| Purpose | Command |
|---------|---------|
| Daemon health + sync status | `flowos status` |
| **Start work on an issue** | `flowos issue start <N>` |
| **Finish issue (push + PR)** | `flowos issue finish <N>` |
| Open PR manually | `flowos pr open` |
| Validate PR body | `flowos pr validate <N>` |
| Validate issue readiness | `flowos issue validate <N>` |
| Audit issue governance | `flowos audit <N>` |
| List / get issues | `flowos issue list` · `flowos issue get <N>` |
| Report progress on current issue | `flowos issue report <progress>` |
| Sync GitHub backlog to local store | `flowos sync` |
| Pre-planning scan (drift, metrics, CI) | `flowos preplan` |
| Governance drift detection | `flowos drift scan` |
| Next issue to work on (quota-aware) | `flowos plan next [--slice <name>]` |
| Create a planning slice | `flowos plan create` |
| Velocity history | `flowos plan velocity` |
| Run CI/CD pipeline | `flowos pipeline run --type <ci\|cd>` |
| Pipeline status | `flowos pipeline status <run-id>` |
| Subscribe to live events | `flowos events subscribe` |
| Send test notification | `flowos notifications test` |
| Code review | `flowos review start` |
| Host check / provision | `flowos host check` · `flowos host provision` |
| Generate release notes | `flowos changelog --milestone <name>` |
| Metrics | `flowos metrics` |

Branch naming: `<prefix>/<slug>-<issue-number>`, prefix = `task|feat|fix|chore|epic` by issue type label. Never call `gh pr create` directly — always `flowos issue finish` / `flowos pr open`.

Config: `$env:APPDATA\flowos-ops\config.json` (Windows) or `~/.config/flowos-ops/config.json`. Override daemon URL per-session with `$env:FLOWOS_DAEMON_URL`.

---

## Legacy CLI — `flowos-github` (FlowOS.Tools.GitHub)

`flowos-github` is retained for governance mutations and planning operations not yet covered by `flowos`. Workflows are thin runners; never add inline JavaScript, PowerShell, or raw `gh api graphql` for process logic.

Publish and activate when the binary is stale:

```powershell
./dev.ps1 tools
. ./scripts/tooling/activate.ps1   # adds .flowos-tooling/bin/ to PATH for the session
```

Config defaults live in `scripts/github/flowos-github.config.json`; override via `FLOWOS_REPO_OWNER`, `FLOWOS_REPO_NAME`, `FLOWOS_PROJECT_NODE_ID`, `FLOWOS_PROJECT_TITLE`.

| Purpose | Command |
|---------|---------|
| Create an issue (validated, audited) | `flowos-github issue create --title <t> --label type:* --label priority:P* --label domain:* --milestone <m> --confirm` |
| GitHub state snapshot (read-only) | `flowos-github state export` |
| Backlog/governance overview | `flowos-github backlog normalize` |
| Drift detection / classification | `flowos-github drift detect` · `flowos-github drift plan` |
| Issue readiness / normalization preview | `flowos-github issue audit --issue <N>` · `flowos-github issue normalize --issue <N> --dry-run` |
| Relation repair preview | `flowos-github relation repair` |
| Project sync preview | `flowos-github project sync --dry-run` |
| PR validation / evidence | `flowos-github pr validate --pr <N>` · `flowos-github pr evidence --pr <N> --out <path>` |
| Delivery capacity (from snapshot) | `flowos-github capacity calculate --snapshot <path>` · `flowos-github capacity forecast --snapshot <path> --iterations <N>` |
| Iteration planning (from snapshot) | `flowos-github iteration candidates --snapshot <path>` · `flowos-github iteration plan --snapshot <path> --capacity <N>` · `flowos-github iteration create --snapshot <path> --capacity <N> --milestone <name> [--dry-run \| --confirm]` |
| Next iteration issue | `flowos-github iteration next [--milestone <name>] [--snapshot <path>] [--json]` |
| Release readiness evaluation | `flowos-github release evaluate --snapshot <path> --milestone <name> [--drift <path>] [--out <path>]` |
| Deployment (`deploy version\|build\|run\|backup`) | See the `flowos-deploy` skill |
| Interactive guided menu | `flowos-github menu` |
| **Legacy start/finish (when flowos daemon unavailable)** | `flowos-github work start --issue <N>` · `flowos-github work finish --issue <N>` |

Daemon-invoked commands (do not call manually unless recovering from downtime): `flowos-github backlog sync`, `flowos-github state export`, `flowos-github health report`, `flowos-github iteration candidates`.

### `--report-out <path>` — machine-readable execution summary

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

Exit codes: `0` = success, `1` = tool/runtime failure, `2` = findings remain.

---

## Delivery and iteration planning — when to use

Use delivery and iteration commands when reasoning about scope, capacity, or planning — not as part of the implementation lifecycle gates. Typical workflows:

- **Before starting a new iteration:** run `flowos-github state export`, then `capacity calculate` to understand available load, `capacity forecast --iterations 3` to project future bandwidth, and `iteration plan --capacity <N>` to produce a ranked candidate list.
- **To create and assign the plan in one step:** run `iteration create --snapshot <path> --capacity <N> --milestone <name> --dry-run` to preview, then `--confirm` to assign and write the manifest to `.tmp/flowos/iterations/<slug>.json`.
- **To pick the next issue to work on:** `flowos plan next [--slice <name>]` reads the local store (after `flowos sync`). `flowos-github iteration next [--snapshot <path>]` reads from a GitHub snapshot. Both print a `flowos issue start <N>` hint.
- **Release readiness:** run `flowos-github release evaluate --snapshot <path> --milestone <name>` before closing a milestone.
- **Capacity units:** size points (XS=1 S=2 M=3 L=5 XL=8). Missing size defaults to M=3 with a warning.

---

## Daemon-maintained artifacts

The `flowos-ops` daemon keeps the following files fresh. Read them at the start of every implementation or PM session.

| File | Updated | Contents |
|------|---------|----------|
| `.tmp/flowos/state/github-state.json` | Daily | Full GitHub state snapshot: issues, PRs, labels, milestones, Project v2 fields. Feed to `capacity`, `iteration`, `release` commands. |
| `.tmp/flowos/context-index/flowos-context-guide.md` | Daily + every commit | Ranked doc map for every workflow. Load rank-1 files for the relevant workflow. |
| `docs/reports/project-health.md` | Weekly (Monday) | Open epics, feature/task breakdown, governance health, blocking gaps. |
| `docs/reports/current-iteration.md` | Weekly (Monday) | Candidate issues for the current iteration, capacity estimate, recommended next actions. |
| `docs/reports/release-readiness.md` | On demand (`flowos-github release evaluate`) | Gate status for the active milestone. |
| `.tmp/flowos/daemon-state.json` | Every poll tick | Daemon cursor and last-run timestamps. Read to understand data freshness. |

**Staleness rule:** if `daemon-state.json` shows `last_state_export` older than 48 hours, run `flowos-github state export` manually before using snapshot-dependent commands.

---

## Local state and context index

- **Context guide** — `.tmp/flowos/context-index/flowos-context-guide.md`, read at the start of every implementation session. Rebuilt by the pre-commit hook on every commit and validated in CI; current on `main`.
- **Work context** — `.tmp/flowos/work-context/<N>.json`, written by `flowos issue start <N>` instead of re-fetching from GitHub.
- **GitHub state snapshot** — `.tmp/flowos/state/github-state.json`, used before querying live GitHub. Respect its `warnings`: project item, pull request, and native sub-issue data are incomplete only when the snapshot reports that specific partial-export warning. Body-mirror parent relations are fallback evidence only; GitHub Relations/Sub-issues remain canonical.

---

## Issue and PR field tables

Issue requirements — every issue needs a `type:*` label, `priority:P*` label, milestone, and (for Feature/Task/Bug) a parent relation:

| Type | Additional required fields |
|------|---------------------------|
| Epic | `Trace Scope:`, `Coverage Goal:` |
| Feature | `Parent relation: #N`, `Trace IDs:`, `Invariants Covered:`, `Events Affected:` |
| Task | `Parent relation: #N`, `Trace IDs:`, `Command/Query Scope:` |
| Bug | `severity:S*` label, `Regression Test Needed:` |

PR requirements (enforced by `flowos pr validate <N>`): required body sections `## Summary`, `## Related Issues`, `## Scope / Impact`, `## Validation`, `## Traceability`, `## Notes`; a `Trace IDs:` line under Traceability; a `Commands run / reason not run:` line under Validation; and a `Closes #N` or `Related: #N` reference. Use `flowos issue finish` / `flowos pr open` to generate a correctly structured body.

---

## Config files — source of truth for automation

| Artifact | Owner | Purpose |
|----------|-------|---------|
| `tools/FlowOS.Tools.GitHub/Defaults/*.cs` | Tool code | Canonical label taxonomy, milestone roadmap, project field schema |
| `scripts/github/flowos-github.config.json` | Repo config | Legacy CLI defaults (owner, repo, project) |
| `scripts/github/backlog-map.flowos.json` | Bootstrap seed only | One-time parent/child hierarchy seed; native relations canonical after seeding |
| `.github/pull_request_template.md` | Repo config | PR body contract |
| `.github/ISSUE_TEMPLATE/*.yml` | Repo config | Required fields per issue type |
| `$env:APPDATA\flowos-ops\config.json` | Local machine | `flowos` CLI daemon URL, repo owner/name |

`scripts/github/label-taxonomy.flowos.json`, `milestones.flowos.json`, and `project-fields.flowos.json` are optional override shims only — the tool uses embedded defaults when they are absent.
