# GitHub Script Migration Inventory

This document tracks the migration status of all PowerShell scripts in `scripts/github/` toward the CLI-first automation model.

**Rule:** `FlowOS.Tools.GitHub` CLI is the canonical interface for all GitHub and process automation.  
PowerShell scripts may only be **thin launchers** — locating the project, calling the CLI, and forwarding exit codes.  
Scripts that contain business logic, report generation, GitHub API calls, or FlowOS process rules must be migrated or deleted.

---

## Migration Status Legend

| Decision | Meaning |
|----------|---------|
| `KeepAsThinLauncher` | Already reduced or will be reduced to a CLI passthrough |
| `ReplaceWithCli` | Logic must move into CLI; script will become thin launcher or be deleted |
| `KeepTemporarily` | Logic not yet in CLI; retain until corresponding CLI command is added |
| `Delete` | Redundant, superseded, or bootstrap-only with no ongoing use |

---

## Script Inventory

### Core Module

| Script | Purpose | Business Logic | GitHub API | Report Gen | Decision | Reason |
|--------|---------|---------------|------------|------------|----------|--------|
| `FlowOS.GitHub.psm1` | Shared PowerShell module (~1800 lines). Exports auth helpers, GraphQL wrappers, issue body generators, project v2 operations, readiness functions | YES | YES | YES | `KeepTemporarily` | Large surface area; functions consumed by many existing scripts. Migrate incrementally as CLI commands absorb each capability. Do not add new functions. |

---

### Issue Readiness & Normalization

| Script | Purpose | Business Logic | GitHub API | Decision | Replacement CLI Command | Reason |
|--------|---------|---------------|------------|----------|------------------------|--------|
| `Test-IssueReadiness.ps1` | Validates a single issue against readiness criteria | YES | YES | `ReplaceWithCli` | `flowos-github issue audit` | Readiness logic already in CLI via `GitHubProcessGuardService`. Script is a PS-wrapper around the same logic. |
| `Set-IssueReady.ps1` | Adds labels and milestone to make an issue ready | YES | YES | `ReplaceWithCli` | `flowos-github issue normalize` | Normalization already in CLI. Script wraps the same mutations. |
| `New-IssueBody.ps1` | Generates issue body templates (Epic/Feature/Task/Bug) | YES | NO | `ReplaceWithCli` | `flowos-github issue body` (future) | Issue body generation is process logic; must move to CLI. Currently no CLI equivalent — see TODOs. |
| `New-DeliveryIssueBody.ps1` | Generates delivery-lifecycle issue bodies | YES | NO | `ReplaceWithCli` | `flowos-github issue body --delivery` (future) | Same as above. |
| `Test-DeliveryPhase.ps1` | Tests delivery lifecycle phase readiness for an issue | YES | YES | `ReplaceWithCli` | `flowos-github issue audit --phase` (future) | Phase-aware readiness check is process logic that belongs in CLI. |
| `Set-IterationCandidate.ps1` | Marks an issue as iteration candidate | YES | YES | `ReplaceWithCli` | `flowos-github issue normalize --preset IterationCandidate` (future) | Iteration candidate activation is a normalization preset. |
| `Publish-ReadinessSummary.ps1` | Posts readiness comment to a GitHub issue | YES | YES | `ReplaceWithCli` | `flowos-github issue comment --summary` (future) | Posting evidence comments is a CLI concern. |

---

### Planning Reports & Health

| Script | Purpose | Business Logic | GitHub API | Decision | Replacement CLI Command | Reason |
|--------|---------|---------------|------------|----------|------------------------|--------|
| `New-PlanningReport.ps1` | Generates planning phase readiness reports | YES | YES | `ReplaceWithCli` | `flowos-github report planning` (future) | Report generation with process logic must move to CLI. |
| `Export-RefinementReports.ps1` | Generates monthly refinement reports | YES | YES | `ReplaceWithCli` | `flowos-github report refinement` (future) | Orchestrates `New-PlanningReport`; same migration target. |
| `Export-ProjectHealthReports.ps1` | Generates project health and iteration reports | YES | YES | `ReplaceWithCli` | `flowos-github report health` (future) | Health analysis with issue body parsing must move to CLI. |
| `Export-ReleaseReadinessReport.ps1` | Generates release readiness report with scoring | YES | YES | `ReplaceWithCli` | `flowos-github report release-readiness` (future) | Weighted scoring and gate logic must move to CLI. |

---

### Backlog Normalization

| Script | Purpose | Business Logic | GitHub API | Decision | Replacement CLI Command | Reason |
|--------|---------|---------------|------------|----------|------------------------|--------|
| `Invoke-BacklogNormalization.ps1` | ~~Orchestrated normalization~~ | — | — | `Deleted` | Replaced by `flowos-github backlog normalize`. Deleted 2026-05-31. |
| `Invoke-BacklogNormalizationAll.ps1` | ~~All-groups normalization alias~~ | — | — | `Deleted` | Alias for above; deleted 2026-05-31. |
| `Set-BacklogRelations.ps1` | ~~Applied sub-issue relations~~ | — | — | `Deleted` | Replaced by `flowos-github relation apply --confirm`. Deleted 2026-05-31. |
| `Repair-BacklogRelationBodyMirrors.ps1` | ~~Repaired body-mirror relation markers~~ | — | — | `Deleted` | Replaced by `flowos-github relation repair --apply --confirm`. Deleted 2026-05-31. |
| `Apply-BacklogRelationsGh.ps1` | ~~Generated GH CLI apply script~~ | — | — | `Deleted` | Fallback superseded by `flowos-github relation apply`. Deleted 2026-05-31. |
| `Test-BacklogRelations.ps1` | ~~Audited backlog hierarchy relations~~ | — | — | `Deleted` | Replaced by `flowos-github relation repair` (dry-run). Deleted 2026-05-31. |
| `New-BacklogNormalizationReport.ps1` | Generates normalization evidence report | YES | YES | `ReplaceWithCli` | `flowos-github backlog normalize` | Script command evidence updated to reference CLI. Migrate when `backlog normalize` embeds evidence block. |
| `Export-BacklogState.ps1` | Exports open issues/milestones/labels as JSON | NO | YES | `ReplaceWithCli` | `flowos-github state export` | **Already superseded.** CLI `state export` command provides equivalent. Retire this script. |

---

### Drift Detection & Apply Plan

| Script | Purpose | Business Logic | GitHub API | Decision | Reason |
|--------|---------|---------------|------------|----------|--------|
| `Export-FlowOSGitHubState.ps1` | Thin launcher for `flowos-github state export` | NO | NO | `KeepAsThinLauncher` | Already reduced to CLI passthrough. Defaults from config file. |
| `Test-FlowOSBacklogDrift.ps1` | Thin launcher for `flowos-github drift detect` | NO | NO | `KeepAsThinLauncher` | Already reduced to CLI passthrough. Defaults from config file. |
| `New-FlowOSDriftApplyPlan.ps1` | Thin launcher for `flowos-github drift plan` | NO | NO | `KeepAsThinLauncher` | Already reduced to CLI passthrough. Defaults from config file. |

---

### Project & Roadmap Bootstrap

| Script | Purpose | Business Logic | GitHub API | Decision | Reason |
|--------|---------|---------------|------------|----------|--------|
| `bootstrap-planning.ps1` | Creates milestones, labels, seed issues for M0/M1 | YES | YES | `KeepTemporarily` | One-time bootstrap with no steady-state use. Will be deleted once equivalent CLI commands exist and the bootstrap is complete. |
| `setup-roadmap-project.ps1` | Creates GitHub Project v2 with custom fields | YES | YES | `KeepTemporarily` | One-time setup. Retire after Project is fully configured. |
| `Set-RoadmapMilestones.ps1` | **Thin launcher** for `flowos-github milestone normalize` | NO | NO | `KeepAsThinLauncher` | **Migrated.** Reduced to thin launcher delegating to CLI. |
| `Set-ProjectFields.ps1` | Sets GitHub Project v2 Work Type field | YES | YES | `ReplaceWithCli` | `flowos-github project sync` (partial equivalent exists) | Field normalization must move to CLI; partial equivalent already in `project sync`. |

---

### Environment & Capabilities

| Script | Purpose | Business Logic | GitHub API | Decision | Reason |
|--------|---------|---------------|------------|----------|--------|
| `Test-FlowOSAutomationEnvironment.ps1` | Validates gh CLI, auth, scopes, env files | NO | YES | `KeepTemporarily` | Useful local diagnostic. No CLI equivalent planned. Acceptable as PS because it tests the local environment, not FlowOS business rules. |
| `Test-BacklogCapabilities.ps1` | **Thin launcher** for `flowos-github auth check --capabilities` | NO | NO | `KeepAsThinLauncher` | **Migrated.** Reduced to thin launcher delegating to CLI. |
| `github-common.ps1` | Shared helpers for bootstrap scripts | NO | NO | `Delete` (with bootstrap scripts) | Only used by `bootstrap-planning.ps1` and `setup-roadmap-project.ps1`. Delete when those scripts are retired. |

---

## Summary Counts

| Decision | Count |
|----------|-------|
| `KeepAsThinLauncher` | 5 |
| `KeepTemporarily` | 4 |
| `ReplaceWithCli` | 6 |
| `Deleted` | 7 |
| `Delete` (deferred) | 1 |
| **Total** | **23 active + 7 deleted** |

---

## Completed Migrations

| Script | Status | CLI Command |
|--------|--------|-------------|
| `Export-BacklogState.ps1` | Superseded (not yet deleted) | `flowos-github state export` |
| `Export-FlowOSGitHubState.ps1` | Reduced to thin launcher | `flowos-github state export` |
| `Test-FlowOSBacklogDrift.ps1` | Reduced to thin launcher | `flowos-github drift detect` |
| `New-FlowOSDriftApplyPlan.ps1` | Reduced to thin launcher | `flowos-github drift plan` |
| `Test-BacklogRelations.ps1` | **Deleted** (2026-05-31) | `flowos-github relation repair` (dry-run) |
| `Set-BacklogRelations.ps1` | **Deleted** (2026-05-31) | `flowos-github relation apply --confirm` |
| `Repair-BacklogRelationBodyMirrors.ps1` | **Deleted** (2026-05-31) | `flowos-github relation repair --apply --confirm` |
| `Apply-BacklogRelationsGh.ps1` | **Deleted** (2026-05-31) | `flowos-github relation apply --plan <plan.json> --confirm` |
| `Invoke-BacklogNormalization.ps1` | **Deleted** (2026-05-31) | `flowos-github backlog normalize` |
| `Invoke-BacklogNormalizationAll.ps1` | **Deleted** (2026-05-31) | `flowos-github backlog normalize` |
| `Test-BacklogCapabilities.ps1` | Thin launcher | `flowos-github auth check --capabilities` |
| `Set-RoadmapMilestones.ps1` | Thin launcher | `flowos-github milestone normalize` |

---

## Remaining Migration TODOs

These CLI commands are needed to complete the migration. Listed in priority order:

1. `flowos-github report health` — absorb `Export-ProjectHealthReports.ps1`
2. `flowos-github report release-readiness` — absorb `Export-ReleaseReadinessReport.ps1`
3. `flowos-github report planning` — absorb `New-PlanningReport.ps1` + `Export-RefinementReports.ps1`
4. `flowos-github issue body` — absorb `New-IssueBody.ps1` + `New-DeliveryIssueBody.ps1`
5. `flowos-github backlog normalize` evidence embed — absorb `New-BacklogNormalizationReport.ps1`

**Do not add new PowerShell scripts with business logic. Each new automation use case must start as a CLI command.**

---

## Issue Closure Notes

| Issue | Condition for closure |
|-------|----------------------|
| #172 | Close after PR merge — local rules / state export / config docs / tests included. |
| #173 | Close after PR merge — drift detect / plan / backlog normalize / relation repair / apply all implemented and legacy scripts deleted. |
| #175 | **Close after PR merge** — `flowos-governance-audit.yml` added: scheduled daily report-only audit via `flowos-github backlog normalize`. |
| #174 | Remains open — safe label / milestone / project field commands not yet complete. |
