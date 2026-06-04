# GitHub Management Automation

## Principles

### CLI-First Rule

**`FlowOS.Tools.GitHub` CLI is the canonical interface for all GitHub and process automation.**

- Business logic lives in the CLI (`tools/FlowOS.Tools.GitHub/`).
- PowerShell scripts are compatibility shims only — thin launchers that call the CLI.
- GitHub Actions must call CLI commands directly where possible.
- ChatGPT, Codex, and Claude must request CLI commands, not raw GraphQL or PowerShell business scripts.

**What ChatGPT/Codex/Claude should do:**
```sh
# Correct — high-level CLI command
flowos-github drift detect
flowos-github state export
flowos-github issue audit --issue 42
```

**What they must never do:**
```sh
# Wrong — raw GraphQL (fragile, unvalidated, mutation-unsafe)
gh api graphql -f query='mutation AddSubIssue...'
```

Historical deleted-script replacement:
```sh
# Test-BacklogRelations.ps1 was replaced by:
flowos-github relation repair
```

### PowerShell Script Rules

A PowerShell script is allowed only if it is a **thin launcher**. A thin launcher may:
- Locate the repository root.
- Call `flowos-github` after installing the CLI. Use `dotnet run --project tools/FlowOS.Tools.GitHub` only as a development fallback.
- Install locally with `pwsh -NoProfile ./scripts/github/Install-FlowOSGitHubCli.ps1`.
- Forward arguments and exit codes.
- Set a default `--token` from an environment variable.

A thin launcher must **not**:
- Parse issue bodies or GitHub API responses.
- Generate markdown or JSON.
- Call GitHub directly (REST or GraphQL).
- Contain FlowOS process rules or scoring logic.
- Mutate GitHub.

Existing PowerShell scripts with business logic are being migrated. See [`github-script-migration.md`](./github-script-migration.md).

---

## Architecture

### Source of Truth (local)

| Artifact | Owner | Purpose |
|----------|-------|---------|
| `docs/process/project-management/*.md` | Process docs | Process rules and human-readable policy |
| `.github/ISSUE_TEMPLATE/*.yml` | Repo config | Required fields per issue type |
| `.github/pull_request_template.md` | Repo config | Required PR structure |
| `tools/FlowOS.Tools.GitHub/Defaults/*.cs` | Tool code | Label taxonomy, milestone roadmap, project field schema |
| `scripts/github/flowos-github.config.json` | Repo config | CLI defaults (owner, repo, project); override via env vars |
| `scripts/github/backlog-map.flowos.json` | Bootstrap seed only | One-time parent/child relation seed; GitHub native relations are canonical after initial seeding |

**`scripts/github/label-taxonomy.flowos.json`, `milestones.flowos.json`, and `project-fields.flowos.json` are no longer sources of truth.** These files are optional override shims — the tool uses its embedded defaults (`Defaults/*.cs`) when they are absent. To update the canonical schema, edit the `Defaults/` source files and rebuild the tool.

### Operational Projection (GitHub)

GitHub holds the live state: issues, labels, milestones, project boards, relations, and pull requests. When it drifts from the source of truth, the CLI detects and plans corrections.

---

## CLI Config File

**`scripts/github/flowos-github.config.json`** supplies defaults so commands can be run without repeating long arguments.

```json
{
  "repository": { "owner": "DMykhalchenko", "name": "FlowOS" },
  "project": { "title": "FlowOS Roadmap" },
  "paths": {
    "backlogMap": "scripts/github/backlog-map.flowos.json",
    "stateOutput": ".tmp/flowos/state/github-state.json",
    "driftOutput": ".tmp/flowos/drift/backlog-drift.md",
    "driftJsonOutput": ".tmp/flowos/drift/backlog-drift.json",
    "driftPlanOutput": ".tmp/flowos/drift/backlog-drift-apply-plan.md"
  }
}
```

Explicit CLI arguments always override config defaults.

To use a different config:
```sh
flowos-github drift detect --config path/to/other.config.json
```

---

## FlowOS.Tools.GitHub CLI Reference

All commands: `flowos-github <noun> <verb> [options]`

### Auth

```sh
# Quick token + GraphQL check:
flowos-github auth check

# Full capability report (non-mutating):
flowos-github auth check --capabilities [--owner <o>] [--repo <r>] [--project <title>] [--out <dir>]
```

Checks token presence, REST API, GraphQL API, repository read, labels, milestones, and Project v2 access. Writes `capabilities.md` and `capabilities.json` to the output directory. Write access cannot be verified without mutation and is reported as `Unknown`.

Exit codes: `0` = all baseline capabilities available, `1` = baseline failure (token missing, repo inaccessible, GraphQL/REST unavailable).

### Issue Commands

```sh
flowos-github issue audit     --owner <o> --repo <r> --issue <n>
flowos-github issue normalize --owner <o> --repo <r> --issue <n> [--dry-run]
flowos-github issue export    --owner <o> --repo <r> --issue <n> --out <path>
```

### Relation Commands

```sh
flowos-github relation ensure --owner <o> --repo <r> --parent <n> --child <n> [--dry-run]
flowos-github relation audit  --owner <o> --repo <r> --map <path> --out <path>
```

### Label & Project Commands

```sh
flowos-github label sync   --owner <o> --repo <r> --taxonomy <path> [--dry-run]
flowos-github project sync --owner <o> --repo <r> --project <title> [--dry-run]
```

### PR Evidence

```sh
flowos-github pr evidence --owner <o> --repo <r> --pr <n> --out <path>
```

### PR Open

```sh
flowos-github pr open --issue <n> [--branch <branch>] [--base <branch>]
```

Normal agent PR creation must use `flowos-github pr open --issue <n>` instead of hand-written `gh pr create` calls. The command reads the implementation issue first, generates a PR body with the repository template headings, closes the exact implementation issue, adds parent context as `Related: #<parent>`, carries over traceability and validation expectations, and attempts supported label/milestone carry-over after PR creation. Project v2 metadata remains `Manual Verification Required` unless the tool explicitly reports that it was verified or applied.

### State Export

```sh
# With config defaults:
flowos-github state export

# Explicit args (override config):
flowos-github state export --owner DMykhalchenko --repo FlowOS \
  --project "FlowOS Roadmap" --out .tmp/flowos/state/github-state.json
```

Exports a deterministic JSON snapshot of open issues, labels, milestones, configured Project v2 items, open pull requests, body-mirror parent relations, and native GitHub sub-issue relations when the API returns them. **Read-only.**

Snapshot warnings are precise partial-export warnings. For example, Project v2 item warnings mean the configured project could not be resolved or read; native sub-issue warnings mean relation evidence could not be fetched and body mirrors remain fallback evidence for that run.

### Drift Detection

```sh
# With config defaults:
flowos-github drift detect

# Explicit args:
flowos-github drift detect \
  --owner DMykhalchenko --repo FlowOS \
  --backlog-map scripts/github/backlog-map.flowos.json \
  --project "FlowOS Roadmap" \
  --out .tmp/flowos/drift/backlog-drift.md \
  --json-out .tmp/flowos/drift/backlog-drift.json
```

Compares local rules to live GitHub state. Generates markdown and JSON reports. **Read-only.**

Exit codes: `0` = no errors, `2` = drift errors found, `1` = tool failure.

### Drift Apply Plan

```sh
# With config defaults:
flowos-github drift plan

# Explicit:
flowos-github drift plan \
  --drift .tmp/flowos/drift/backlog-drift.json \
  --out .tmp/flowos/drift/backlog-drift-apply-plan.md
```

Classifies each finding from a drift report. **Read-only — no mutations.**

| Classification | Meaning |
|----------------|---------|
| `SafeToApply` | Deterministic, reversible — create label, add relation from map |
| `RequiresConfirmation` | Correct direction but overwrites data — needs human approval |
| `ManualOnly` | Requires human judgment — conflicts, missing trace IDs |
| `Unsupported` | No local config available to auto-apply |

---

### Relation Repair

```sh
# Detect missing/conflicting body-mirror relations (dry-run):
flowos-github relation repair

# Detect AND apply safe relations (requires both flags):
flowos-github relation repair --apply --confirm

# Explicit args:
flowos-github relation repair \
  --owner DMykhalchenko --repo FlowOS \
  --backlog-map scripts/github/backlog-map.flowos.json \
  --out .tmp/flowos/relations/relation-repair-plan.json
```

Reads the backlog map, audits each issue body for the expected parent relation, and generates a plan. **Dry-run by default.** Mutation requires `--apply --confirm` (both flags required).

Classifications: `SafeToApply` — relation missing, no conflict; `ManualOnly` — conflicting or cross-repo, never auto-applied.

Exit codes: `0` = clean, `2` = manual-only items found, `1` = failure.

### Relation Apply

```sh
# Dry-run preview:
flowos-github relation apply

# Apply with confirmation:
flowos-github relation apply --confirm

# Explicit plan path:
flowos-github relation apply --plan .tmp/flowos/relations/relation-repair-plan.json --confirm
```

Reads a previously generated repair plan and applies `SafeToApply` actions only. Preserves existing body content. Never duplicates `Parent relation` lines. **Dry-run by default.**

### Backlog Normalize

```sh
# With config defaults (report-only):
flowos-github backlog normalize

# Explicit:
flowos-github backlog normalize \
  --owner DMykhalchenko --repo FlowOS \
  --project "FlowOS Roadmap" \
  --out .tmp/flowos/backlog-normalization
```

Orchestrates: drift detection → drift plan → relation repair plan. **Report-only. Never mutates GitHub.** Writes `backlog-normalize-summary.md` and `.json` to the output directory.

### Milestone Normalize

```sh
# Dry-run (default):
flowos-github milestone normalize

# Explicit args:
flowos-github milestone normalize \
  --owner DMykhalchenko --repo FlowOS \
  --roadmap scripts/github/milestones.flowos.json \
  --out .tmp/flowos/milestones

# Apply safe changes:
flowos-github milestone normalize --apply --confirm
```

Reads `milestones.flowos.json` (or `--roadmap` path), compares configured milestones against GitHub milestones, and generates a plan. **Dry-run by default.** Mutation requires both `--apply` and `--confirm`.

| Classification | Meaning |
|----------------|---------|
| `SafeToApply` | Milestone absent from GitHub and fully defined in config — safe to create |
| `RequiresConfirmation` | Milestone exists but description or due date differs from config |
| `ManualOnly` | Ambiguous title match — manual rename required |
| `Info` | GitHub milestone not in local config — no action taken |

Rules:
- Never deletes milestones.
- Never renames a milestone.
- Unknown GitHub milestones produce `Info` entries only.

Exit codes: `0` = clean, `2` = manual-only items found, `1` = failure.

---

## Thin Launchers (PowerShell)

Three thin launchers exist as compatibility entry points. They forward directly to the CLI:

```powershell
.\scripts\github\Export-FlowOSGitHubState.ps1          [-Token <token>]
.\scripts\github\Test-FlowOSBacklogDrift.ps1            [-Token <token>]
.\scripts\github\New-FlowOSDriftApplyPlan.ps1
.\scripts\github\Test-BacklogCapabilities.ps1           [-Owner <o>] [-Repo <r>] [-OutDir <dir>]
.\scripts\github\Set-RoadmapMilestones.ps1              [-Owner <o>] [-Repo <r>] [-Apply] [-Confirm]
.\scripts\github\flowos-github.ps1                      [<args>...]
```

These wrappers contain no business logic. All behavior is in the CLI.

> **Note:** `Test-BacklogRelations.ps1`, `Set-BacklogRelations.ps1`, `Repair-BacklogRelationBodyMirrors.ps1`, `Apply-BacklogRelationsGh.ps1`, `Invoke-BacklogNormalization.ps1`, and `Invoke-BacklogNormalizationAll.ps1` have been deleted — use CLI commands directly.

---

## GitHub Actions Integration

GitHub Actions workflows are triggers and runners only — they must not contain business logic, PowerShell scripts, or mutation-capable commands. All automation behavior lives in the CLI.

### Scheduled Governance Audit

**`.github/workflows/flowos-governance-audit.yml`** runs daily at 04:00 UTC and on `workflow_dispatch`.

- Runs `flowos-github backlog normalize` in **report-only mode**.
- Uploads `.tmp/flowos/**` as a retention artifact.
- Injects the normalization summary into the GitHub Actions step summary.
- **Never mutates GitHub** — no `--apply`, no `--confirm`.
- Requires only `contents: read`, `issues: read`, `pull-requests: read`.

If Project v2 access is unavailable with the default `GITHUB_TOKEN`, the CLI reports a partial capability warning and continues — it does not fail or mutate.

Mutations (relation repair apply, label sync, milestone normalize apply) must be triggered **manually** via direct CLI invocation with explicit `--apply --confirm` flags. They are not wired into any scheduled workflow.

```yaml
# Correct — read-only report
dotnet run --project tools/FlowOS.Tools.GitHub --configuration Release --no-build \
  -- flowos-github backlog normalize

# Never in a scheduled workflow:
# -- flowos-github relation repair --apply --confirm
# -- flowos-github relation apply --confirm
```

### Process Guard Workflows

`issue-process-guard.yml` and `pr-process-guard.yml` enforce process rules at submission time and are separate from this governance layer.

---

## Mutation Safety Rules

1. Run `drift detect` before any apply operation.
2. Review `drift plan` output before applying.
3. `SafeToApply` actions can be automated from explicit configuration.
4. `ManualOnly` actions must never be automated.
5. `state export`, `drift detect`, and `drift plan` never mutate GitHub.
6. `relation repair --apply --confirm` and `relation apply --confirm` are the apply layer for relation repairs. `label sync` and `project sync` are the apply layer for label/project mutations.

---

## Migration Status

PowerShell scripts with business logic are tracked in [`github-script-migration.md`](./github-script-migration.md).

**Current state (2026-05-31):**
- 5 scripts are thin launchers (Export-FlowOSGitHubState, Test-FlowOSBacklogDrift, New-FlowOSDriftApplyPlan, Test-BacklogCapabilities, Set-RoadmapMilestones).
- 4 scripts are kept temporarily (bootstrap / environment validation).
- 5 scripts need migration to CLI commands.
- 6 scripts deleted this iteration (replaced by CLI).
- 1 script (`Export-BacklogState.ps1`) deleted (2026-05-31) — superseded by `flowos-github state export`.

**Do not add new PowerShell scripts with business logic.**  
All new automation use cases must start as CLI commands.
