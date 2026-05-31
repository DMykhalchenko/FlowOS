# GitHub Automation Scripts

## Purpose

Reusable and safe GitHub PM automation for FlowOS. Prefer these wrappers over one-off `gh` and GraphQL commands.

## Setup

1. Install GitHub CLI (`gh --version`).
2. Authenticate (`gh auth status`).
3. Ensure required scopes:
   - `repo`
   - `read:org`
   - `project`
   - `read:project`
4. Create optional local `.env` (do not commit it). Defaults are in repository-root `.env.example`.

If scopes are missing:

```powershell
gh auth refresh -h github.com -s repo,read:org,read:project,project
```

## Quick Start: Backlog Normalization

Use the CLI to audit, plan, and apply backlog normalization.

```sh
# Read-only report (drift + relations)
flowos-github backlog normalize

# Relation repair plan (dry-run)
flowos-github relation repair

# Apply safe relation repairs
flowos-github relation repair --apply --confirm
```

Start with `backlog normalize` to see the full drift + relation picture.
Use `relation repair` before any apply step.
Treat `ManualOnly` items as stop; `RequiresConfirmation` items require human review.
Reports are written to `.tmp/flowos/backlog-normalization/`.

## Files

- `FlowOS.GitHub.psm1` - reusable helpers for env loading, auth checks, JSON/GraphQL wrappers, issue reads, readiness checks, and manual fallback messages.
- `Test-IssueReadiness.ps1` - read-only readiness checker. Outputs `PASS`, `WARN`, or `BLOCKED`.
- `Set-IssueReady.ps1` - safe readiness preset runner with `-WhatIf` support and post-condition verification.
- `New-IssueBody.ps1` - generates process-guard-compliant issue body presets for Epic/Feature/Task/Bug.
- `bootstrap-planning.ps1` - creates/updates milestones, labels, and seed planning issues.
- `setup-roadmap-project.ps1` - prepares roadmap Project fields, links planning issues, and can sync selected field values.
- `Test-DeliveryPhase.ps1` - lifecycle phase readiness check (read-only).
- `New-PlanningReport.ps1` - generates markdown planning/refinement/iteration reports (read-only) with optional `-Issue` context.
- `Export-RefinementReports.ps1` - generates repository-persisted monthly refinement reports (`docs/reports/m0-refinement.md` and `docs/reports/m1-refinement.md`).
- `Export-ProjectHealthReports.ps1` - generates repository-persisted project-health and current-iteration reports (`docs/reports/project-health.md` and `docs/reports/current-iteration.md`).
- `Export-ReleaseReadinessReport.ps1` - generates repository-persisted release-readiness report with deterministic scoring (`docs/reports/release-readiness.md`).
- `Set-IterationCandidate.ps1` - checks iteration candidate readiness, applies only safe metadata updates, then prints post-condition state.
- `New-DeliveryIssueBody.ps1` - lifecycle-aware issue body generator for Epic/Feature/Task/Bug (`ProcessAutomation` input maps to `Process/Automation` output).
- `Publish-ReadinessSummary.ps1` - posts readiness summary comments with guaranteed real newlines and rejects malformed literal newline markers (`\n`, `/n`).
- `Test-FlowOSAutomationEnvironment.ps1` - validates local GitHub automation prerequisites and prints PASS/WARN/BLOCKED diagnostics.
- `New-BacklogNormalizationReport.ps1` - generates a backlog normalization evidence report (legacy PS; will migrate to CLI).

## `.env` Usage

- `.env.example` contains non-secret defaults used by automation.
- `.env` can override defaults locally.
- Do not commit `.env`.

Current defaults include repository identity, milestone/project names, readiness/status labels, and trace fallback values.

## Common Commands

```powershell
pwsh -NoProfile -Command "Import-Module ./scripts/github/FlowOS.GitHub.psm1 -Force"
pwsh -NoProfile ./scripts/github/Test-IssueReadiness.ps1 -Issue 44
pwsh -NoProfile ./scripts/github/Test-IssueReadiness.ps1 -Issue 44 -Preset ProcessGuardParity
pwsh -NoProfile ./scripts/github/Set-IssueReady.ps1 -Issue 44 -Preset M0QualityGate -WhatIf
pwsh -NoProfile ./scripts/github/Set-IssueReady.ps1 -Issue 44 -Preset M0QualityGate
pwsh -NoProfile ./scripts/github/New-IssueBody.ps1 -Type Task -ParentLink "https://github.com/DMykhalchenko/FlowOS/issues/65" -OutFile .tmp/issue-task.md -WhatIf
pwsh -NoProfile ./scripts/github/New-IssueBody.ps1 -Type Feature -ParentLink "https://github.com/DMykhalchenko/FlowOS/issues/38"
```

## Delivery Lifecycle Automation

Quarter planning:

```powershell
pwsh -NoProfile ./scripts/github/New-PlanningReport.ps1 -Phase QuarterPlan -Milestone "M1 - Core Operations MVP"
```

Quarter/design report using issue context:

```powershell
pwsh -NoProfile ./scripts/github/New-PlanningReport.ps1 -Phase Design -Issue 68
```

Monthly refinement:

```powershell
pwsh -NoProfile ./scripts/github/New-PlanningReport.ps1 -Phase MonthlyRefinement -Milestone "M1 - Core Operations MVP"
pwsh -NoProfile ./scripts/github/Export-RefinementReports.ps1
pwsh -NoProfile ./scripts/github/Export-ProjectHealthReports.ps1 -Milestone "M0 - Foundation & Pre-MVP Setup" -Iteration "M0 Quality Gates"
pwsh -NoProfile ./scripts/github/Export-ReleaseReadinessReport.ps1 -Milestone "M0 - Foundation & Pre-MVP Setup"
```

Iteration planning:

```powershell
pwsh -NoProfile ./scripts/github/Test-DeliveryPhase.ps1 -Phase IterationPlanning -Iteration "M0 Quality Gates"
```

Iteration planning with warning-as-fail behavior:

```powershell
pwsh -NoProfile ./scripts/github/Test-DeliveryPhase.ps1 -Phase IterationPlanning -Iteration "M0 Quality Gates" -FailOnWarning
```

## Backlog Normalization Automation

1. Capability check

```sh
flowos-github auth check --capabilities
```

2. Export state

```sh
flowos-github state export
```

3. Backlog normalize report (drift + relation audit, read-only)

```sh
flowos-github backlog normalize
```

4. Relation repair — dry-run plan

```sh
flowos-github relation repair
```

5. Apply safe relation repairs

```sh
flowos-github relation repair --apply --confirm
```

6. Apply a previously generated repair plan

```sh
flowos-github relation apply --plan .tmp/flowos/relations/relation-repair-plan.json --confirm
```

7. Optional milestone normalization

```sh
flowos-github milestone normalize --apply --confirm
```

Design readiness:

```powershell
pwsh -NoProfile ./scripts/github/Test-DeliveryPhase.ps1 -Phase Design -Issue 68
```

Implementation readiness:

```powershell
pwsh -NoProfile ./scripts/github/Test-DeliveryPhase.ps1 -Phase Implementation -Issue 44
```

Issue body generation:

```powershell
pwsh -NoProfile ./scripts/github/New-DeliveryIssueBody.ps1 -Type Task -WorkType Design -ParentLink "https://github.com/DMykhalchenko/FlowOS/issues/68"
```

Iteration candidate dry-run with post-condition output:

```powershell
pwsh -NoProfile ./scripts/github/Set-IterationCandidate.ps1 -Issue 68 -Iteration "M0 Quality Gates" -WhatIf
pwsh -NoProfile ./scripts/github/Publish-ReadinessSummary.ps1 -Issue 146 -Phase Implementation -State WARN -Command "pwsh -NoProfile ./scripts/github/Test-DeliveryPhase.ps1 -Phase Implementation -Issue 146" -Warnings @("Readiness field not verifiable from current issue payload.") -Checklist @("Verify Project/Status/Readiness/Iteration fields")
```

## Standard PM Workflow Commands

Quarterly planning:

```powershell
pwsh -NoProfile ./scripts/github/New-PlanningReport.ps1 -Phase QuarterPlan -Milestone "M1 - Core Operations MVP"
```

Monthly refinement:

```powershell
pwsh -NoProfile ./scripts/github/New-PlanningReport.ps1 -Phase MonthlyRefinement -Milestone "M1 - Core Operations MVP"
```

Iteration planning:

```powershell
pwsh -NoProfile ./scripts/github/Test-DeliveryPhase.ps1 -Phase IterationPlanning -Iteration "M0 Quality Gates"
```

Design readiness:

```powershell
pwsh -NoProfile ./scripts/github/Test-DeliveryPhase.ps1 -Phase Design -Issue 68
```

Implementation readiness:

```powershell
pwsh -NoProfile ./scripts/github/Test-DeliveryPhase.ps1 -Phase Implementation -Issue 44
```

PR review:

```powershell
pwsh -NoProfile ./scripts/github/Test-DeliveryPhase.ps1 -Phase PRReview -Issue 44
```

Closeout:

```powershell
pwsh -NoProfile ./scripts/github/New-PlanningReport.ps1 -Phase Closeout -Iteration "M0 Quality Gates"
```

Issue body creation:

```powershell
pwsh -NoProfile ./scripts/github/New-DeliveryIssueBody.ps1 -Type Task -WorkType Design -ParentLink "https://github.com/DMykhalchenko/FlowOS/issues/68"
```

Candidate activation:

```powershell
pwsh -NoProfile ./scripts/github/Set-IterationCandidate.ps1 -Issue 68 -Iteration "M0 Quality Gates" -WhatIf
```

Guidance:

1. Start with read-only commands.
2. Use `-WhatIf` before any mutation-capable script.
3. Treat `BLOCKED` as stop.
4. Treat `WARN` as proceed only with explicit manual verification or documented M0 fallback.
5. Attach command outputs to PR body under `FlowOS Automation Evidence`.

## Process-Guard Awareness

Current issue body requirements include:

- All issue types: `Project`
- Task issues: `Parent issue link`, `Trace IDs:`, `Command/Query Scope:`
- Bug issues: `Severity` (S1-S4 or severity label), `Regression Test Needed`
- Feature issues: `Parent relation` or `Parent Epic link`, `Trace IDs:`, `Invariants Covered:`, `Events Affected:`
- Epic issues: `Trace Scope:`, `Coverage Goal:`

Preset functions in `FlowOS.GitHub.psm1`:
- `New-FlowOSEpicIssueBody`
- `New-FlowOSFeatureIssueBody`
- `New-FlowOSTaskIssueBody`
- `New-FlowOSBugIssueBody`

Issue type guidance:
- Use `Task` presets for engineering/tooling/process work that implements a bounded technical change.
- Use `Feature` presets for user-facing/domain increments.
- Use `Epic` presets for cross-issue objectives.
- Use `Bug` presets for defects with severity + regression expectation.

Dry-run/read-only validation example:

```powershell
# Dry-run file write (no mutation)
pwsh -NoProfile ./scripts/github/New-IssueBody.ps1 -Type Task -ParentLink "https://github.com/DMykhalchenko/FlowOS/issues/65" -OutFile .tmp/issue-task.md -WhatIf

# Read-only output check in console
pwsh -NoProfile ./scripts/github/New-IssueBody.ps1 -Type Task -ParentLink "https://github.com/DMykhalchenko/FlowOS/issues/65"

# Local parity check mirroring .github/workflows/issue-process-guard.yml
pwsh -NoProfile ./scripts/github/Test-IssueReadiness.ps1 -Issue 72 -Preset ProcessGuardParity
```

## Limitations and Manual Fallback

- Project v2/relation mutation is not auto-applied by `Set-IssueReady.ps1` yet.
- Script prints exact manual steps and does not claim success for fields it did not mutate.
- If GraphQL/Project operations are unavailable, follow printed manual steps and rerun readiness check.

## Safe Automation Principles

1. Use wrappers/modules for repeated operations.
2. Use `-WhatIf` before mutation runs.
3. Verify post-conditions after every mutation attempt.
4. Do not trust exit code alone for GraphQL/Project operations.
5. If mutation is unavailable, print manual fallback and return warnings.
