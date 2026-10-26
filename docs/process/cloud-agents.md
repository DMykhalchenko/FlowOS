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
- PowerShell 7 (`pwsh`) was in the pilot image but is **not** in every image: the smoke run (#8607, a `main`-based session) found none. `./dev.ps1` needs it. Check `which pwsh`; if it is missing, `dotnet tool install --global PowerShell` worked (7.6.9, about 7 s, nuget.org reachable) and `~/.dotnet/tools` must be on `PATH`. Neither script installs it yet.
- Docker is installed but `dockerd` must be started by hand; `scripts/cloud/start-docker.sh` does it (measured: daemon up in 1 s).
- `./dev.ps1 fast`: 257 s cold in the smoke run (60 s restore, 195 s Debug build; excludes the `pwsh` install), about 100 s warm in the pilot.
- Postgres and Testcontainers work once Docker is running.

## Prohibitions

- Do not run `activate.ps1`, `flowos`, `gh issue` or `gh pr`.
- Do not attach other repositories to the session (`add_repo` or the repository picker). A session works on this repository only.
- Open no pull requests. A cloud session pushes branches; the maintainer reviews and opens PRs locally with `flowos`.

## Starting a session

Open `https://claude.ai/code?prompt=<url-encoded prompt>&repositories=DMykhalchenko/FlowOS&environment=<environment name or id>` and pick the branch in the branch control. Until `scripts/cloud/` and this file are on `main`, select the branch that contains them.

## Environment setup in claude.ai

- **Network access:** Custom, with the default allowed list plus `builds.dotnet.microsoft.com`, `ci.dot.net`, `dotnetcli.azureedge.net`, `dotnetcli.blob.core.windows.net`.
- **Setup script:** `bash scripts/cloud/setup.sh`.

**Measured (smoke run, #8607):** the environment's Setup script runs **after** the clone (clone finished 11:22:57.10, Setup script started 11:22:57.29), so the repository exists on disk when it runs.

**UNVERIFIED:** that `bash scripts/cloud/setup.sh` works as the Setup script. The smoke session cloned the default branch, which has no `scripts/cloud/`, so no repository script could be called. It needs a session started with the branch that holds `scripts/cloud/` selected. The fallback needs no setup script: the `SessionStart` hook in `.claude/settings.json` runs `scripts/cloud/setup.sh` and `scripts/cloud/start-docker.sh` when `CLAUDE_CODE_REMOTE=true`, and is a no-op in local sessions.

## Module audits

`docs/process/cloud-audit-template.md` is the audit a cloud session performs per module.
