---
name: flowos-build
description: FlowOS build, test, and coverage commands (./dev.ps1 fast|ci|coverage|integration), the GitHub automation tool build, the build-stamp cache, and how verbose build output is offloaded from context. Load when building, running tests or coverage, reasoning about the pre-commit / pre-push gates, or deciding when to delegate a verbose run to a subagent.
---

# FlowOS Build & Test Reference

```sh
# Fast check — build + unit tests (the pre-commit hook runs this automatically)
./dev.ps1 fast

# Full CI — build + unit tests + coverage XML + format check (the pre-push hook runs this)
./dev.ps1 ci

# Unit tests only, with Coverlet XML + HTML report (artifacts/coverage-report/)
./dev.ps1 coverage

# Full integration run — unit tests + container tests (RequiresContainer) + merged coverage report
# Requires Podman or Docker daemon running locally. Run before opening a PR that touches container-tested code.
./dev.ps1 integration

# [LEGACY — fallback only] Build the GitHub automation tool
# Use only when flowos-github is needed for governance mutations not in `flowos`.
# Activate: . ./scripts/tooling/activate.ps1
dotnet build tools/FlowOS.Tools.GitHub/FlowOS.Tools.GitHub.csproj -c Debug --nologo
dotnet test  tools/FlowOS.Tools.GitHub.Tests/FlowOS.Tools.GitHub.Tests.csproj -c Debug --nologo
```

Coverage HTML report is written to `artifacts/coverage-report/index.html`. `reportgenerator` must be installed first — `./dev.ps1 setup` handles this.

If the pre-commit hook fails, fix the issue — never use `--no-verify`. Do not run `./dev.ps1 fast` separately just before committing; the hook does it, and a build-stamp cache skips duplicate runs.

## Build-stamp cache — avoiding duplicate runs

`dev.ps1` writes a stamp after each successful `fast`/`ci` run:

- `fast` stamp — keyed on the staged tree hash (`git write-tree`), consumed by the pre-commit hook.
- `ci` stamp — keyed on the HEAD commit hash, consumed by the pre-push hook.

If the same tree/commit was already built and tested, the hook skips the redundant run. The stamp invalidates automatically when staged content or HEAD changes. Consequence: commit immediately after implementation is complete; the hook is the gate.

The `integration` stage does not write a stamp — it is a developer convenience and is never a hook gate. To run container tests before push, set `FLOWOS_HOOK_INTEGRATION=1`; the pre-push hook will run `./dev.ps1 integration` instead of `./dev.ps1 ci` when this variable is set.

## Offloading verbose output

Build and test runs are the noisiest commands in this repo. Two mechanisms keep their bulk out of the main context:

- **Build-output filter hook** — a `PreToolUse(Bash)` hook (`.claude/hooks/filter-build-output.sh`, registered in `.claude/settings.json`) rewrites `dotnet build`, `dotnet test`, and `./dev.ps1 fast|ci|coverage|integration` to drop the per-project `Project -> …/X.dll` success lines while keeping every warning, error, test result, timing, and summary. The original exit code is preserved (via `PIPESTATUS`), so a failing build is never masked. It ignores commands that already pipe or redirect, and degrades to a no-op if neither `jq` nor `python3` is available. Set `FLOWOS_BUILD_FILTER=off` to disable for a session.
- **Delegate to a subagent** — for a full test sweep, a long log scan, or fetching/processing large documentation, delegate to a subagent (the Agent tool — e.g. `Explore` for read-only investigation). The verbose output stays in the subagent's context and only a summary returns to the main conversation. Prefer this whenever a command's raw output is large and you only need its conclusion.
