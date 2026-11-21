# Local Tooling Environment Isolation

Trace ID: TRC-PROC-LOCAL-ENV-001

## flowos-ops Setup

`flowos-ops` is the H+A DevOps tooling daemon that replaces `flowos-github` as the primary agent-assisted
development workflow tool. It runs as a containerised gRPC daemon backed by a local PostgreSQL instance.

### Prerequisites

- Podman (rootless) — `podman --version` must succeed
- .NET SDK 11 beside the SDK 10 this repo's `global.json` pins (10.0.300) — the CLI targets .NET 11, and `./dev.ps1 tools` runs its pack and install from the flowos-ops checkout, where SDK 11 resolves (flowos-ops#3032; setup: flowos-ops `docs/dev-machine-setup.md` §1)
- `gh` CLI authenticated (`gh auth status`)
- `GH_TOKEN` or `GITHUB_TOKEN` env var, or `gh auth token` output available

### Installation (one-time per machine)

```powershell
# 1. Install the flowos CLI as a global dotnet tool
#    Set FLOWOS_CLI_SOURCE to the private NuGet feed if not on NuGet.org yet:
#    $env:FLOWOS_CLI_SOURCE = "https://nuget.pkg.github.com/DMykhalchenko/index.json"
. ./scripts/tooling/activate.ps1   # installs if missing, adds to PATH

# 2. Provision host directories and default config
flowos host provision

# 3. Configure the daemon compose/.env in the flowos-ops clone
#    (the daemon container is private and runs separately from this repo)
#    Set GITHUB_TOKEN, GITHUB_REPO_OWNER, GITHUB_REPO_NAME,
#    DOCS_ROOT_PATH, GIT_WORKING_DIR, PIPELINE_WORKING_DIR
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
- `flowos plan create` / `flowos plan slices` fail on a fresh DB — `Capacity` and `ProcessPct`
  columns are missing from the `slices` table. Apply manually:
  `ALTER TABLE slices ADD COLUMN "Capacity" integer NOT NULL DEFAULT 0`
  `ALTER TABLE slices ADD COLUMN "ProcessPct" integer NOT NULL DEFAULT 20`
  A proper EF Core migration is tracked in DMykhalchenko/flowos-ops.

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

Recorded, not redirected:
- `FLOWOS_USER_CLI_HOME` -> the `DOTNET_CLI_HOME` the redirect above displaced (the caller's, or the
  user profile when unset)

### `DOTNET_CLI_HOME` also owns the global tool store

`dotnet tool ... --global` resolves its store from `DOTNET_CLI_HOME`, so the redirect moves *global
tool installs* into `.flowos-tooling/dotnet-cli-home/.dotnet/tools` — a directory nothing puts on
`PATH`. That is correct for the isolation this document is about and wrong for the one command whose
job is to provision the tools the operator's shell runs: under the redirect, `dotnet tool list --global`
reads the repo-local store, and an install lands beside the gates rather than on `PATH` while
`~/.dotnet/tools` keeps whatever it had — with the step printing success either way (FlowOS#5088). For
the CLI the store stayed empty and so `dev.ps1 tools` chose *install* every time, because the install
it chose could not succeed (the `--prerelease` half above); `dev.ps1 setup` had no such second defect,
so `reportgenerator` really did install — into
`.flowos-tooling/dotnet-cli-home/.dotnet/tools`, where `Get-Command` cannot see it, so `dev.ps1
coverage` asks for a `setup` that installs it there again, indefinitely.

So provisioning does not run under the redirect. `scripts/tooling/flowos-cli-tool.ps1` owns every
global-tool invocation this repo makes — the flowos CLI and `reportgenerator` — and swaps
`DOTNET_CLI_HOME` back to `FLOWOS_USER_CLI_HOME` for the duration of each one, restoring it
afterwards; both stages print the store they wrote to, so a green run names its target instead of
leaving it assumed. One resolver (`Get-FlowOSUserCliHome`) answers for both the store written to and
the path reported, because the two disagreeing is the same class of silent miss. Covered by
`pwsh tests/Scripts/Test-CliToolProvisioning.ps1`.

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

Hooks are orchestration wrappers only. FlowOS process logic stays in `flowos` CLI and `dev.ps1`. `.githooks/pre-commit.ps1` calls `flowos context rebuild` on every commit — it is not left to `flowos sync` alone.

Gates are **non-blocking by default** (see `AGENTS.md` → *Implementation Lifecycle*): build and tests never block `commit`/`push` unless explicitly opted in. Pre-commit runs only fast checks; pre-push skips local CI entirely.

Pre-commit runs:
- optional read-only GitHub metadata check when explicitly enabled (`flowos audit <N>` / `flowos pr validate <N>`)
- staged C# formatting
- `flowos context rebuild`
- `flowos diagram check` / `flowos ui canon-check --staged` when relevant files are staged
- `pwsh ./dev.ps1 fast` only when `FLOWOS_HOOK_BUILD=1` is set

Pre-push runs:
- optional read-only GitHub metadata check when explicitly enabled
- `pwsh ./dev.ps1 ci` only when `FLOWOS_HOOK_CI=1` is set — otherwise local CI is skipped and the daemon pipeline is the gate

Hook switches:
- `FLOWOS_HOOK_GITHUB_CHECKS=1` opts in to network-dependent GitHub checks.
- `FLOWOS_HOOK_ISSUE=<N>` runs `flowos audit <N>` when GitHub checks are enabled.
- `FLOWOS_HOOK_PR=<N>` runs `flowos pr validate <N>` when GitHub checks are enabled.

Branch name auto-detection: when `FLOWOS_HOOK_GITHUB_CHECKS=1` and neither `FLOWOS_HOOK_ISSUE` nor `FLOWOS_HOOK_PR` is set, the hook extracts the issue number from the current branch name. Branches created with `flowos issue start <N>` end with `-<N>`, so the audit runs automatically without any additional environment variable. Set `FLOWOS_HOOK_ISSUE` or `FLOWOS_HOOK_PR` explicitly to override.

GitHub hook checks are read-only. Hooks must not close issues, edit PRs, apply project fields, repair relations, or run mutation-capable commands implicitly.

## Desktop Notifications

The `flowos` daemon raises OS desktop notifications on lifecycle events — `issue start` (metadata
completeness), `issue finish` (PR opened), CI test results (pass/fail), deploy events (success/fail +
health), consolidated per-poll issue/PR activity, and a twice-daily health-report summary.
Notifications are ambient, glanceable, and never block the command.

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
