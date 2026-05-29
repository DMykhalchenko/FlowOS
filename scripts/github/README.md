# GitHub Automation Scripts

## Purpose

Reusable automation scripts for FlowOS GitHub planning and roadmap setup.

## Files

- `bootstrap-planning.ps1` - creates/updates milestones, labels, and seed planning issues.
- `setup-roadmap-project.ps1` - prepares a roadmap project (fields), links planning issues, and can sync field values.
- `lib/github-common.ps1` - shared `gh` helpers used by both scripts.

## Prerequisites

1. GitHub CLI installed (`gh --version`).
2. Authenticated session:
   - `gh auth status`
3. Required token scopes:
   - `repo`
   - `read:org`
   - `project`
   - `read:project`

If scopes are missing:

```powershell
gh auth refresh -h github.com -s repo,read:org,read:project,project
```

## Usage

Bootstrap planning artifacts:

```powershell
pwsh ./scripts/github/bootstrap-planning.ps1 -Repo DMykhalchenko/FlowOS
```

Bootstrap + create delivery project (if needed):

```powershell
pwsh ./scripts/github/bootstrap-planning.ps1 -Repo DMykhalchenko/FlowOS -CreateProject
```

Setup roadmap project and link issues:

```powershell
pwsh ./scripts/github/setup-roadmap-project.ps1 -Owner DMykhalchenko -Repo FlowOS -ProjectTitle "FlowOS Roadmap"
```

Run roadmap setup and force bootstrap first:

```powershell
pwsh ./scripts/github/setup-roadmap-project.ps1 -Owner DMykhalchenko -Repo FlowOS -ProjectTitle "FlowOS Roadmap" -RunBootstrap
```

Run roadmap setup + sync project field values from issue labels/milestone:

```powershell
pwsh ./scripts/github/setup-roadmap-project.ps1 -Owner DMykhalchenko -Repo FlowOS -ProjectTitle "FlowOS Roadmap" -SyncFieldValues
```

One-shot full flow (bootstrap + roadmap + field sync):

```powershell
pwsh ./scripts/github/setup-roadmap-project.ps1 -Owner DMykhalchenko -Repo FlowOS -ProjectTitle "FlowOS Roadmap" -RunBootstrap -SyncFieldValues
```

## Expected Output

Scripts print explicit statuses:

- `[created] ...`
- `[updated] ...`
- `[exists] ...`
- `[skipped] ...`
- `[synced] ...`

This is the source of truth for what changed.

## Troubleshooting

`missing required scopes [read:project]`:
- run `gh auth refresh -h github.com -s repo,read:org,read:project,project`

`gh: The term 'gh' is not recognized`:
- install GitHub CLI and restart shell.

Project not visible in repository `Projects` tab:
- user-level project may need to be linked via `Link a project`.

No items linked to roadmap:
- ensure issues exist and have `type:epic|type:feature|type:task` labels.

## Maintenance Notes

- Keep field names aligned with `docs/process/project-management/github-project-management.md`.
- Keep labels aligned with `docs/process/project-management/label-taxonomy.md`.
- Prefer extending `lib/github-common.ps1` instead of duplicating `gh` command wrappers.
