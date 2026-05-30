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

## Files

- `FlowOS.GitHub.psm1` - reusable helpers for env loading, auth checks, JSON/GraphQL wrappers, issue reads, readiness checks, and manual fallback messages.
- `Test-IssueReadiness.ps1` - read-only readiness checker. Outputs `PASS`, `WARN`, or `BLOCKED`.
- `Set-IssueReady.ps1` - safe readiness preset runner with `-WhatIf` support and post-condition verification.
- `bootstrap-planning.ps1` - creates/updates milestones, labels, and seed planning issues.
- `setup-roadmap-project.ps1` - prepares roadmap Project fields, links planning issues, and can sync selected field values.

## `.env` Usage

- `.env.example` contains non-secret defaults used by automation.
- `.env` can override defaults locally.
- Do not commit `.env`.

Current defaults include repository identity, milestone/project names, readiness/status labels, and trace fallback values.

## Common Commands

```powershell
pwsh -NoProfile -Command "Import-Module ./scripts/github/FlowOS.GitHub.psm1 -Force"
pwsh -NoProfile ./scripts/github/Test-IssueReadiness.ps1 -Issue 44
pwsh -NoProfile ./scripts/github/Set-IssueReady.ps1 -Issue 44 -Preset M0QualityGate -WhatIf
pwsh -NoProfile ./scripts/github/Set-IssueReady.ps1 -Issue 44 -Preset M0QualityGate
```

## Process-Guard Awareness

Current issue body requirements include:

- Task issues: `Parent issue link`, `Trace IDs:`, `Command/Query Scope:`
- Bug issues: `Severity` (S1-S4 or severity label), `Regression Test Needed`
- Feature issues: `Parent relation` or `Parent Epic link`, `Trace IDs:`, `Invariants Covered:`, `Events Affected:`
- Epic issues: `Trace Scope:`, `Coverage Goal:`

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
