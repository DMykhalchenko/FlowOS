# GitHub Script Migration Inventory

Trace ID: TRC-PROC-GITHUB-MIGRATION-001


All PowerShell scripts in `scripts/github/` have been deleted. The CLI-first migration is complete in terms of script removal. Some CLI replacement commands are still pending implementation.

**Rule:** `FlowOS.Tools.GitHub` CLI is the canonical interface for all GitHub and process automation. No PowerShell scripts with business logic may be added.

---

## Current State of `scripts/github/`

Only JSON config/seed files and `README.md` remain:

| File | Purpose |
|------|---------|
| `flowos-github.config.json` | CLI defaults (owner, repo, project, paths) |
| `backlog-map.flowos.json` | Bootstrap seed for parent/child hierarchy |
| `label-taxonomy.flowos.json` | Optional override shim for label definitions |
| `milestones.flowos.json` | Optional override shim for milestone roadmap |
| `project-fields.flowos.json` | Optional override shim for project field definitions |
| `README.md` | Quick-start guide |

---

## Deleted Scripts — Full Inventory

### Core Module

| Script | Deleted | Reason |
|--------|---------|--------|
| `FlowOS.GitHub.psm1` | Yes | Shared PS module consumed by all deleted scripts; no longer needed. |

### Issue Readiness & Normalization

| Script | Deleted | CLI Replacement | CLI Status |
|--------|---------|----------------|------------|
| `Test-IssueReadiness.ps1` | Yes | `flowos-github issue audit` | Partial — phase-aware audit (`--phase`) pending |
| `Set-IssueReady.ps1` | Yes | `flowos-github issue normalize` | Available |
| `New-IssueBody.ps1` | Yes | `flowos-github issue body` | Not yet implemented |
| `New-DeliveryIssueBody.ps1` | Yes | `flowos-github issue body --delivery` | Not yet implemented |
| `Test-DeliveryPhase.ps1` | Yes | `flowos-github issue audit --phase` | Not yet implemented |
| `Set-IterationCandidate.ps1` | Yes | `flowos-github issue normalize --preset IterationCandidate` | Not yet implemented |
| `Publish-ReadinessSummary.ps1` | Yes | `flowos-github issue comment --summary` | Not yet implemented |

### Planning Reports & Health

| Script | Deleted | CLI Replacement | CLI Status |
|--------|---------|----------------|------------|
| `New-PlanningReport.ps1` | Yes | `flowos-github report planning` | Not yet implemented |
| `Export-RefinementReports.ps1` | Yes | `flowos-github report planning` | Not yet implemented |
| `Export-ProjectHealthReports.ps1` | Yes | `flowos-github report health` | Not yet implemented |
| `Export-ReleaseReadinessReport.ps1` | Yes | `flowos-github report release-readiness` | Not yet implemented |

### Backlog Normalization

| Script | Deleted | CLI Replacement |
|--------|---------|----------------|
| `Invoke-BacklogNormalization.ps1` | Yes (2026-05-31) | `flowos-github backlog normalize` |
| `Invoke-BacklogNormalizationAll.ps1` | Yes (2026-05-31) | `flowos-github backlog normalize` |
| `Set-BacklogRelations.ps1` | Yes (2026-05-31) | `flowos-github relation apply --confirm` |
| `Repair-BacklogRelationBodyMirrors.ps1` | Yes (2026-05-31) | `flowos-github relation repair --apply --confirm` |
| `Apply-BacklogRelationsGh.ps1` | Yes (2026-05-31) | `flowos-github relation apply --plan <plan.json> --confirm` |
| `Test-BacklogRelations.ps1` | Yes (2026-05-31) | `flowos-github relation repair` (dry-run) |
| `New-BacklogNormalizationReport.ps1` | Yes | `flowos-github backlog normalize` |
| `Export-BacklogState.ps1` | Yes (2026-05-31) | `flowos-github state export` |

### Drift Detection & Apply Plan

| Script | Deleted | CLI Replacement |
|--------|---------|----------------|
| `Export-FlowOSGitHubState.ps1` | Yes | `flowos-github state export` |
| `Test-FlowOSBacklogDrift.ps1` | Yes | `flowos-github drift detect` |
| `New-FlowOSDriftApplyPlan.ps1` | Yes | `flowos-github drift plan` |

### Project & Roadmap Bootstrap

| Script | Deleted | Note |
|--------|---------|------|
| `bootstrap-planning.ps1` | Yes | One-time bootstrap; bootstrap complete. |
| `setup-roadmap-project.ps1` | Yes | One-time setup; project configured. |
| `Set-RoadmapMilestones.ps1` | Yes | `flowos-github milestone normalize` |
| `Set-ProjectFields.ps1` | Yes | `flowos-github project sync` (partial) |

### Environment & Capabilities

| Script | Deleted | CLI Replacement |
|--------|---------|----------------|
| `Test-FlowOSAutomationEnvironment.ps1` | Yes | `flowos-github auth check --capabilities` |
| `Test-BacklogCapabilities.ps1` | Yes | `flowos-github auth check --capabilities` |
| `github-common.ps1` | Yes | (helper for deleted bootstrap scripts) |

---

## Pending CLI Implementation

These CLI commands are needed to close coverage gaps left by deleted scripts. Until implemented, the corresponding phase checks require manual verification.

| CLI Command | Replaces | Priority |
|-------------|---------|---------|
| `flowos-github issue audit --phase` | `Test-DeliveryPhase.ps1` | P2 |
| `flowos-github report planning` | `New-PlanningReport.ps1`, `Export-RefinementReports.ps1` | P2 |
| `flowos-github report health` | `Export-ProjectHealthReports.ps1` | P2 |
| `flowos-github report release-readiness` | `Export-ReleaseReadinessReport.ps1` | P2 |
| `flowos-github issue body` | `New-IssueBody.ps1`, `New-DeliveryIssueBody.ps1` | P3 |

---

## Issue Closure Notes

| Issue | Condition for closure |
|-------|----------------------|
| #172 | Closed — local rules / state export / config docs / tests included. |
| #173 | Closed — drift detect / plan / backlog normalize / relation repair / apply all implemented and legacy scripts deleted. |
| #175 | Closed — governance audit replaced by `flowos-github daemon` scheduled tasks (#632). |
| #174 | Remains open — pending CLI commands above and project assign command. |
