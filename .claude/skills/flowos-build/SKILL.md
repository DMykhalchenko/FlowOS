---
name: flowos-build
description: FlowOS build, test, and coverage commands (./dev.ps1 fast|ci|coverage|integration), the GitHub automation tool build, and the build-stamp cache that skips duplicate hook runs. Load when building, running tests or coverage, or reasoning about the pre-commit / pre-push gates.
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

# Build the GitHub automation tool only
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
