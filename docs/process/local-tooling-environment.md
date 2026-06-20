# Local Tooling Environment Isolation

Trace ID: TRC-PROC-LOCAL-ENV-001

## flowos-ops Setup

`flowos-ops` is the H+A DevOps tooling daemon that replaces `flowos-github` as the primary agent-assisted
development workflow tool. It runs as a containerised gRPC daemon backed by a local PostgreSQL instance.

### Prerequisites

- Podman (rootless) — `podman --version` must succeed
- .NET SDK 10+ — for building the CLI tool
- `gh` CLI authenticated (`gh auth status`)
- `GH_TOKEN` or `GITHUB_TOKEN` env var, or `gh auth token` output available

### Installation (one-time per machine)

```powershell
# 1. Clone the flowos-ops repo
git clone https://github.com/Ligare-Method/flowos-ops.git "$env:USERPROFILE\flowos-ops"

# 2. Build and install the flowos CLI as a global dotnet tool
dotnet pack "$env:USERPROFILE\flowos-ops\src\FlowOS.Ops.CLI\FlowOS.Ops.CLI.csproj" `
  -c Release --output "$env:USERPROFILE\flowos-ops\.nupkg"
dotnet tool install --global FlowOS.Ops.CLI `
  --add-source "$env:USERPROFILE\flowos-ops\.nupkg" --version 0.1.0

# 3. Provision host directories and default config
flowos host provision --repo-root "$env:USERPROFILE\flowos-ops"

# 4. Edit compose/.env — set GITHUB_TOKEN, GITHUB_REPO_OWNER, GITHUB_REPO_NAME
#    DOCS_ROOT_PATH, GIT_WORKING_DIR, PIPELINE_WORKING_DIR for full pipeline support
notepad "$env:USERPROFILE\flowos-ops\compose\.env"
```

**`compose/.env` minimum settings for FlowOS:**

```env
POSTGRES_PASSWORD=devpassword
GITHUB_TOKEN=<from gh auth token>
GITHUB_REPO_OWNER=dmykhalchenko
GITHUB_REPO_NAME=FlowOS
DOCS_ROOT_PATH=/workspace/docs
DOCS_CONTEXT_INDEX_PATH=/workspace/.tmp/flowos/context-index
GIT_WORKING_DIR=/workspace
PIPELINE_WORKING_DIR=/workspace
PIPELINE_IMAGE_NAME=flowos
PIPELINE_REGISTRY=ghcr.io
DOCKER_EXE=podman
```

### Daemon startup (per session or on boot)

The daemon requires Kestrel to be configured for HTTP/2 (for gRPC). This is set in
`appsettings.json` (`Kestrel.EndpointDefaults.Protocols = Http2`). Start it with:

```powershell
# Option A — via flowos CLI (after flowos deploy config)
flowos deploy config `
  --compose-file "$env:USERPROFILE\flowos-ops\compose\docker-compose.dev.yml" `
  --tool podman
flowos deploy start --detach

# Option B — directly via podman (if the CLI fails)
$pgConn = "Host=compose-db-1;Port=5432;Database=flowos_ops;Username=ops;Password=devpassword"
$ghToken = gh auth token
podman compose -f "$env:USERPROFILE\flowos-ops\compose\docker-compose.dev.yml" build
podman run -d --name compose-db-1 `
  --network compose_default `
  ... (see compose/docker-compose.dev.yml for full config)
```

### CLI configuration (one-time after daemon is running)

```powershell
# Set daemon URL and repo for this session (or set permanently in %APPDATA%\flowos-ops\config.json)
$env:FLOWOS_DAEMON_URL = "http://localhost:5050"

# Configure via flowos init
flowos init --daemon-url http://localhost:5050 --repo-owner dmykhalchenko --repo-name FlowOS

# Or edit config directly
$config = Get-Content "$env:APPDATA\flowos-ops\config.json" | ConvertFrom-Json
$config.daemonUrl = "http://localhost:5050"
$config.repoOwner = "dmykhalchenko"
$config.repoName  = "FlowOS"
$config | ConvertTo-Json | Set-Content "$env:APPDATA\flowos-ops\config.json"
```

### Verify setup

```powershell
# All checks should pass (Telegram warning is expected/optional)
flowos host check --repo-root "$env:USERPROFILE\flowos-ops"

# Verify daemon health and sync status
flowos status

# Sync FlowOS backlog to local store
flowos sync

# Test event streaming (Ctrl+C to stop)
flowos events subscribe
```

### Known gaps (as of 2026-06-20)

- `flowos deploy start --detach` may fail on Windows (UseShellExecute + compose path issue).
  **Workaround:** use `podman run` directly as shown in Option B above.
- `flowos host provision` git-hooks step fails on Windows due to WSL bash path translation.
  **Workaround:** manually run `bash scripts/setup-hooks.sh` from WSL.
- Volume mount for `/workspace` (FlowOS git dir) is not in the upstream compose file.
  **Workaround:** add a `docker-compose.override.yml` in `compose/` with the volume mount.
  Without this, `Docs:RootPath` and `Git:WorkingDir` features are degraded.
- **`flowos issue start N` / `flowos issue finish N` are non-functional** — `git` is not installed
  in the daemon container image. Branch creation and push fail. See pilot gap log in #1471.
  **Workaround:** use `flowos-github work start/finish --issue N` on the host machine.
- `flowos plan create` / `flowos plan slices` fail on a fresh DB — `Capacity` and `ProcessPct`
  columns are missing from the `slices` table. Apply manually:
  `ALTER TABLE slices ADD COLUMN "Capacity" integer NOT NULL DEFAULT 0`
  `ALTER TABLE slices ADD COLUMN "ProcessPct" integer NOT NULL DEFAULT 20`
  A proper EF Core migration is tracked in Ligare-Method/flowos-ops.

---

## Purpose

Define the deterministic repository-local environment model for FlowOS quality gates and git hooks.

## Why This Exists

Recent failures showed instability from shared mutable machine state:

- NuGet lock contention in user-profile temp paths.
- User-level `NuGet.Config` lock/access conflicts.
- Inconsistent `DOTNET_CLI_HOME` behavior across tools/shells.
- Hook runs diverging from direct `dev.ps1` execution.

FlowOS mitigates this by bootstrapping a repo-local tooling environment before local gate execution.

## Canonical Bootstrap

Bootstrap script:
- `scripts/tooling/flowos-local-env.ps1`

Used by:
- `dev.ps1`
- `.githooks/pre-commit.ps1`
- `.githooks/pre-push.ps1`

This ensures direct script runs and hook runs share the same environment model.

## Repository-Local Paths

All local tooling state is rooted under:
- `.flowos-tooling/`

Configured paths:
- `DOTNET_CLI_HOME` -> `.flowos-tooling/dotnet-cli-home`
- `NUGET_PACKAGES` -> `.flowos-tooling/nuget/packages`
- `NUGET_HTTP_CACHE_PATH` -> `.flowos-tooling/nuget/http-cache`
- `NUGET_SCRATCH` -> `.flowos-tooling/nuget/scratch`
- `TEMP` / `TMP` -> `.flowos-tooling/tmp`
- `APPDATA` -> `.flowos-tooling/appdata`
- `LOCALAPPDATA` -> `.flowos-tooling/localappdata`

Additional defaults:
- `DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1`
- `DOTNET_CLI_TELEMETRY_OPTOUT=1`

## Normal Usage

1. Configure hooks once:
   - `pwsh ./dev.ps1 setup`
2. Publish local FlowOS tools when the hook tool commands are missing or stale:
   - `pwsh ./dev.ps1 tools`
3. Run fast local gate:
   - `pwsh ./dev.ps1 fast`
4. Run full local gate:
   - `pwsh ./dev.ps1 ci`
5. Run coverage gate:
   - `pwsh ./dev.ps1 coverage`

## Git Hook Tool Actions

Hooks are orchestration wrappers only. FlowOS process logic stays in `flowos-context`, `flowos-github`, and `dev.ps1`.

Pre-commit runs:
- `flowos-context index build`
- `flowos-context guide build`
- `flowos-context index validate`
- optional read-only GitHub metadata check when explicitly enabled
- staged C# formatting
- `./dev.ps1 fast`

Pre-push runs:
- `flowos-context index validate`
- optional read-only GitHub metadata check when explicitly enabled
- `./dev.ps1 ci`

Hook switches:
- `FLOWOS_HOOK_CONTEXT_INDEX=0` skips context index/guide actions.
- `FLOWOS_HOOK_GITHUB_CHECKS=1` opts in to network-dependent GitHub checks.
- `FLOWOS_HOOK_ISSUE=<N>` runs `flowos-github issue audit --issue <N>` when GitHub checks are enabled.
- `FLOWOS_HOOK_PR=<N>` runs `flowos-github pr validate --pr <N>` when GitHub checks are enabled.

Branch name auto-detection: when `FLOWOS_HOOK_GITHUB_CHECKS=1` and neither `FLOWOS_HOOK_ISSUE` nor `FLOWOS_HOOK_PR` is set, the hook extracts the issue number from the current branch name. Branches created with `flowos-github dev start --issue <N>` end with `-<N>`, so the audit runs automatically without any additional environment variable. Set `FLOWOS_HOOK_ISSUE` or `FLOWOS_HOOK_PR` explicitly to override.

GitHub hook checks are read-only. Hooks must not close issues, edit PRs, apply project fields, repair relations, or run mutation-capable commands implicitly.

## Desktop Notifications

`flowos-github` raises OS desktop notifications on lifecycle events — `work start` (whether the
started issue has complete process metadata, and what is missing if not), `work finish` (PR opened),
`ci test` (pass/fail), `deploy run` (success/fail + health), the daemon's consolidated per-poll
issue/PR activity, and a twice-daily health-report summary. Notifications are ambient, glanceable,
and never block the command.

The `ci test` notification carries the stage detail: passed/failed/**skipped** counts, a per-suite
breakdown (unit / integration / component / architecture, parsed from the trx — UI/E2E and container
suites are excluded from the gate), and the linter results (analyzer-warning count and format check).

- **Linux dependency:** the Linux sender shells out to `notify-send` (libnotify — package
  `libnotify-bin` on Debian/Ubuntu). When `notify-send` is absent, no display is available, or the
  process is non-interactive/CI, the notifier no-ops silently — it never throws or blocks. macOS uses
  `osascript`; Windows uses BurntToast / WinRT toast.
- **Opt-out:** set `FLOWOS_NO_DESKTOP_NOTIFY=1` (also `true`/`yes`) to suppress all desktop
  notifications. The test suite sets this automatically so runs never pop a toast.

## Troubleshooting

### NuGet lock contention

Symptoms:
- lock file access errors under `%TEMP%/NuGetScratch/lock`
- `NuGet.Config` lock/access errors

Checks:
- ensure `Tooling environment root:` is printed by `dev.ps1`
- verify environment variables are set in the running shell

Mitigation:
- close parallel `dotnet` processes
- rerun command after lock release
- if stale local state suspected, run reset steps below

### Hook behavior mismatch

Checks:
- `git config core.hooksPath` should be `.githooks`
- hook scripts should exist and be executable
- `dev.ps1` should print tooling environment root in hook output

## Environment Reset

Safe reset steps:

1. Stop active local `dotnet` commands.
2. Delete `.flowos-tooling/`.
3. Rerun `pwsh ./dev.ps1 ci`.

This rebuilds isolated caches and temp folders.

## Regression Validation

Use this minimal validation path:

1. `pwsh ./dev.ps1 fast`
2. `pwsh ./dev.ps1 ci`
3. `git commit` triggers pre-commit hook (or run `.githooks/pre-commit.ps1`)
4. `git push` triggers pre-push hook (or run `.githooks/pre-push.ps1`)

Expected:
- all paths use the same repo-local bootstrap
- no `--no-verify` needed under normal operation
