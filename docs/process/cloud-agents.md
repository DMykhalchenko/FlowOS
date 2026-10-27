# Cloud Agents

Trace ID: TRC-PROC-CLOUD-AGENTS-001

Single source for running Claude Code in an Anthropic-managed cloud VM against this repository. Other docs link here and do not repeat it.

## What runs where

| Task | Cloud VM | Local / GitHub CI |
|---|---|---|
| Build and unit tests: `pwsh -c "./dev.ps1 fast"`, `./dev.ps1 test` | yes | yes |
| Testcontainers suites (inside `./dev.ps1 test`) | yes, once Docker is up | yes |
| `./dev.ps1 ci` | **no** — 9 lint steps need blocked hosts | yes |
| `flowos`, `. ./scripts/tooling/activate.ps1` | **no** — need the private flowos-ops source and the daemon | yes |
| `gh issue`, `gh pr` | **no** — GitHub GraphQL is blocked by the cloud proxy (HTTP 403) | yes |
| Read-only REST: `gh api repos/DMykhalchenko/FlowOS/...` | yes | yes |

**Do not run `./dev.ps1 ci` in cloud (9 lint steps need blocked hosts); `ci` runs locally and in GitHub CI.** `dev.ps1` is deliberately not changed for cloud.

## Facts measured in the pilot

- .NET SDK is pinned in `global.json` (`rollForward: disable`). The image's default install picks the latest SDK, which `global.json` refuses; `scripts/cloud/setup.sh` installs exactly the pinned one.
- PowerShell 7 (`pwsh`) was in the pilot image but is **not** in every image: the smoke run (#8607, a `main`-based session) found none. `./dev.ps1` needs it. `scripts/cloud/setup.sh` installs it with `dotnet tool install --global PowerShell` (7.6.9, about 7 s, nuget.org reachable) when missing and symlinks `~/.dotnet/tools/pwsh` into `/usr/local/bin`, because `~/.dotnet/tools` is not on `PATH` in new shells. It also prints one line with the presence and version of dotnet, pwsh, docker, gh, jq, python3 and node, so every session's start log records the image.
- Docker is installed but `dockerd` must be started by hand; `scripts/cloud/start-docker.sh` does it (measured: daemon up in 1 s).
- `./dev.ps1 fast`: 257 s cold in the smoke run (60 s restore, 195 s Debug build; excludes the `pwsh` install), about 100 s warm in the pilot.
- Postgres and Testcontainers work once Docker is running.
- Docker Hub rate-limits pulls (HTTP 429), which fails every Testcontainers suite with `failed to resolve reference "docker.io/library/postgres:16-alpine"`. `start-docker.sh` pulls the image named in `tests/FlowOS.Tests.TestKit/SharedPostgresContainer.cs` from `mirror.gcr.io/library/`, retags it and logs the digest. The mirror digest was not compared with the official manifest (Docker Hub was rate-limited), so CI and local runs remain the authority for integration suites.

## Reading results

- Read a command's exit code from its own log or `$?`, not from a background wrapper: a wrapper reported exit 0 while the log's own `EXIT=1` was the result.
- Do not read `DateTimeOffset.UtcNow` in new tests (`WallClockReadGuardTests`, TIME-003); use fixed instants.
- An integration project that could not run is "not run", never "green", and the PR Validation section says so.

## Prohibitions

- Do not run `activate.ps1`, `flowos`, `gh issue` or `gh pr`.
- Do not attach other repositories to the session (`add_repo` or the repository picker). A session works on this repository only.
- Open no pull requests. A cloud session pushes branches; the maintainer reviews and opens PRs locally with `flowos`.

## Starting a session

Open `https://claude.ai/code?prompt=<url-encoded prompt>&repositories=DMykhalchenko/FlowOS&environment=<environment name or id>` and pick the branch in the branch control. Until `scripts/cloud/` and this file are on `main`, select the branch that contains them.

## Environment setup in claude.ai

- **Network access:** Custom, with the default allowed list plus `builds.dotnet.microsoft.com`, `ci.dot.net`, `dotnetcli.azureedge.net`, `dotnetcli.blob.core.windows.net`.
- **Setup script:** `bash scripts/cloud/setup.sh`.

**Measured (smoke run, #8607):** the Setup script runs **after** the clone (clone finished 12:01:13.495, Setup script started 12:01:13.501), so the repository exists on disk when it runs. On a session started from the branch holding `scripts/cloud/`, the Setup script (configured, 844 bytes) finished in 20 ms with no SDK installed, so it did not call `setup.sh`; whether `bash scripts/cloud/setup.sh` works as the Setup field stays unconfirmed until that field is read and set. The working path is the `SessionStart` hook in `.claude/settings.json`: it runs `scripts/cloud/setup.sh` and `scripts/cloud/start-docker.sh` when `CLAUDE_CODE_REMOTE=true` (no-op locally) and installed the pinned SDK and started `dockerd` (trace in `/tmp/claude-preload.out`, `/tmp/dockerd.log`). `./dev.ps1 fast` took 243 s cold (60.5 s restore, 178.8 s Debug build).

## Module audits

`docs/process/cloud-audit-template.md` is the audit a cloud session performs per module.
