---
name: flowos-build
description: FlowOS build, test, and coverage commands (pwsh ./dev.ps1 fast|ci|coverage|integration), the flowos CLI install/update, the build-stamp cache, and how verbose build output is offloaded from context. Load when building, running tests or coverage, reasoning about the pre-commit / pre-push gates, or deciding when to delegate a verbose run to a subagent.
---

# FlowOS Build & Test Reference

**Invoke it as `pwsh ./dev.ps1 …`, never `./dev.ps1 …`.** The file is not executable (mode `-rw-rw-r--`),
so a bare `./dev.ps1` exits **126 — Permission denied**, having run nothing. That failure is easy to
misread as "the tooling is missing" or, worse, to miss entirely: a follow-up `grep -c '[FAIL]'` over the
empty output returns `0`, which looks like a clean run. **126 and 127 mean the measurement never
happened** — check the exit code before you read anything into the output.

```sh
# Fast check — BUILD ONLY, no tests (Invoke-Restore + Invoke-Build). Pre-commit runs this ONLY
# when FLOWOS_HOOK_BUILD=1 (opt-in); by default the build is non-blocking and runs on push via
# the daemon pipeline. Do not rely on `fast` to catch a test regression — it can't, it never runs
# tests. Use `pwsh ./dev.ps1 test` for tests without coverage, or `ci`/`coverage` below.
pwsh ./dev.ps1 fast

# Unit tests only, no coverage
pwsh ./dev.ps1 test

# Full CI — build + unit tests + coverage XML + format check. Pre-push runs this ONLY when
# FLOWOS_HOOK_CI=1 (opt-in); by default local CI is skipped and CI runs on push — the GitHub Actions
# `ci` workflow, which invokes this same entry point, plus the daemon pipeline's flowos/ci when the
# build-node fleet is serving (paused by owner ruling 2026-09-02 — FlowOS#4951).
pwsh ./dev.ps1 ci

# Unit tests only, with Coverlet XML + HTML report (artifacts/coverage-report/)
pwsh ./dev.ps1 coverage

# Full integration run — unit tests + container tests (RequiresContainer) + merged coverage report
# Requires a reachable container endpoint (see below). Run before opening a PR that touches container-tested code.
pwsh ./dev.ps1 integration

# Install or update the flowos CLI (global dotnet tool: FlowOS.Ops.CLI)
# Set FLOWOS_CLI_SOURCE to the private NuGet feed if needed:
# $env:FLOWOS_CLI_SOURCE = "https://nuget.pkg.github.com/DMykhalchenko/index.json"
# Both paths go through scripts/tooling/flowos-cli-tool.ps1, which exists because two things about
# this install are counter-intuitive and each made it fail silently (FlowOS#5088): every build of the
# CLI is a PRERELEASE (0.3.74-1012+<sha>), so a `dotnet tool` command without --prerelease reports
# "not found in NuGet feeds" naming the feed the package is in; and dev.ps1 redirects DOTNET_CLI_HOME
# into .flowos-tooling/, which is also where `--global` would install — beside the gates, not on PATH.
# The run prints the store it wrote to; check that line rather than the success line.
pwsh ./dev.ps1 tools
. ./scripts/tooling/activate.ps1   # adds ~/.dotnet/tools to PATH for the session

# Add an EF migration for a module — runs `dotnet ef migrations add` against the module's own
# design-time factory (no --startup-project needed) and strips the UTF-8 BOM `dotnet ef` always
# writes, which otherwise fails the `charset = utf-8` format gate on the plain migration file
# (FlowOS#3435 — 137 of 137 prior migrations had this stripped by hand, invisibly, before this
# wrapper existed). Module is the folder name under src/Modules/ (Payments, LearningPaths, …).
pwsh ./dev.ps1 migration -Module Payments -Name AddPaymentExpiry
```

Coverage HTML report is written to `artifacts/coverage-report/index.html`. `reportgenerator` must be installed first — `pwsh ./dev.ps1 setup` handles this.

**Gates are non-blocking by default** — build and tests never block `commit`/`push`. Pre-commit runs only fast checks: gitleaks secret scan + `dotnet format` of staged files, plus two content gates that warn (never block) by default — **canon-check** (`flowos ui canon-check --staged`, when `src/Web/**` is staged; enforce with `FLOWOS_HOOK_CANON=1`) and **diagram-drift** (`flowos diagram check <touched-modules>`, when a module's `Domain/*.cs` is staged; enforce with `FLOWOS_HOOK_DIAGRAM=1`). A drift finding means a module's class diagram no longer matches its domain types — regenerate with `flowos diagram check --fix <Module>`. Pre-push skips local CI. Build + tests run on push, and **two executors can post a check**: the GitHub Actions `ci` workflow (`.github/workflows/ci.yml`, which runs this same `./dev.ps1 ci` rather than re-declaring the steps) and the daemon pipeline, which posts `flowos/ci` from a build-node run. **The fleet is PAUSED by owner ruling (2026-09-02, FlowOS#4951)** — paused, not decommissioned — so GHA is what actually runs today. Do not start a build node to make a queued `flowos/ci` move. `main`'s required context is already the GitHub Actions `ci` check (`contexts:["ci"]`, measured under an admin credential 2026-09-02), so an unresolved `flowos/ci` does not block GitHub's gate — it blocks `flowos pr merge`, which is a tracked defect (flowos-ops#1597) rather than a chore for you. Opt in to local synchronous gates with `FLOWOS_HOOK_BUILD=1` (pre-commit `./dev.ps1 fast`) or `FLOWOS_HOOK_CI=1` (pre-push `./dev.ps1 ci`) — both stamp-cached (below). If a gate (or a hook check) fails, fix it — never use `--no-verify`. SSH push drops (`Connection closed by remote host`) are mitigated by a keepalive: `git config core.sshCommand "ssh -o ServerAliveInterval=15 -o ServerAliveCountMax=4"`.

## Container-backed suites — the endpoint, not the CLI (FlowOS#3434)

`dev.ps1` resolves a container endpoint before it decides anything about the `RequiresContainer` suites, and **exports it** so the child `dotnet test` inherits it (`scripts/tooling/container-runtime.ps1`). Every run says which mode it chose, so a green run is never ambiguous:

- `[container suites INCLUDED] endpoint unix:///run/user/<uid>/podman/podman.sock (podman-socket)` — the suites ran. `(…, started for this run)` means `dev.ps1` started `podman.socket` itself.
- `[container suites SKIPPED] no container runtime endpoint — …` — the suites did **not** run, and the stage still completes green. They are skipped, never reported as failures.
- `pwsh ./dev.ps1 integration` is an explicit request for them, so it stops with one sentence instead of skipping.

**Why detection asserts the endpoint and not `podman info`.** `podman info` succeeds via libpod with no docker-compat socket reachable at all (flowos-ops#531), and the reverse also lies: a socket that answers `_ping` is still invisible to Testcontainers unless `DOCKER_HOST` names it. That second shape cost a session — the probe passed, the suites ran, and 76 fixture constructors threw `Docker is either not running or misconfigured`, which reads as "container tests are broken again" and hides any real regression among them.

**Manual fallback**, if you need the endpoint in a shell of your own (or `dev.ps1` cannot start the socket):

```bash
systemctl --user start podman.socket
export DOCKER_HOST="unix:///run/user/$(id -u)/podman/podman.sock"
export TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE="/run/user/$(id -u)/podman/podman.sock"
export TESTCONTAINERS_RYUK_DISABLED=true   # the reaper cannot bind-mount the API socket rootless
```

Detection logic is covered by `pwsh tests/Scripts/Test-ContainerRuntimeDetection.ps1`, which drives the real resolver with injected probes. CLI provisioning is covered the same way by `pwsh tests/Scripts/Test-CliToolProvisioning.ps1` (injected runner — starts no `dotnet` and installs nothing).

## Step timings

Every `dev.ps1` stage ends with a per-step timing table (name, seconds, share of the stage) and prints it on failure too, so a red run still shows where the time went. Lint steps also report how many files they checked and how many failed (`checked 41 · passed 40 · failed 1`; `?` when a tool failed with output that could not be attributed to files — never 0). Under GitHub Actions the same table is appended to the run's step summary. Use it as the baseline before changing what a stage runs (flowos-ops#2537); the helper is `scripts/tooling/step-timing.ps1`, covered by `pwsh tests/Scripts/Test-StepTiming.ps1`.

## Test counts and the slowest assemblies

`dev.ps1` writes TRX for every test run (`artifacts/test-results`, or the coverage directory) and reads it back: the `Test` row of the step table shows `checked · passed · failed` (executed tests; skipped and unreadable files are noted beside it), and the run prints its five slowest assemblies — also into the GitHub step summary. The numbers come from the TRX `<Counters>`, not from the console, which names only some failing tests. The TRX logger is VSTest's (`--logger trx`); the solution is xunit v2 on VSTest, so the `Microsoft.Testing.Extensions.TrxReport` / `--report-trx` route does not apply (see flowos-ops#2537, F3).

## The CI summary document

Every stage also writes `artifacts/ci-summary.json` (`FLOWOS_CI_SUMMARY_PATH` overrides the path), on a failed run too: the same facts as the step table and the test report, as one machine-readable document, so a reader that is not a person (the daemon building a chat card, a dashboard) takes them from the run instead of scraping a log. It carries `schemaVersion` (adding a field keeps it, changing one raises it), the stage and change scope, the run's GitHub identifiers (repository, run id and attempt, ref, `sha` (for a pull request GitHub's test merge), `headSha` (the head a check names; `FLOWOS_CI_HEAD_SHA`, null when not told), pull request number, run URL), every step (seconds, status, checked/failed, and the reason a failed step gave), and, when tests ran, the totals, every assembly, the **failing tests** (name, outcome, a one-line message, the first stack frame under the repository root as `path:line`; capped at 50 with `failuresTruncated`) and the ten slowest tests. The GitHub job summary renders the same data: failing tests first, then slowest assemblies and slowest tests.

`.github/workflows/ci.yml` uploads the document as the `ci-summary` artifact on every run (14 days) and the TRX files as `test-results-trx` only when the run failed (7 days): a TRX of the container-backed assemblies is tens of megabytes, and an artifact quota is shared by every pull request. Both uploads use the first-party `actions/upload-artifact`, pinned to a commit like the other actions; no third-party action is used for reporting.

## CI change scope

`./dev.ps1 ci -ChangeScope light` skips the `FlowOS.Tests.Integration.*` suites and the Release publish check; `.github/workflows/ci.yml` passes it only for a pull request whose changed paths are all documentation/process files (`scripts/tooling/ci-scope.ps1`, tests in `tests/Scripts/Test-CiScope.ps1`). Default is `full`, so a local run is never light. Rules and the reason it is an allowlist: `docs/process/quality-gates.md` → *CI change scope*.

## Build-stamp cache — avoiding duplicate runs

`dev.ps1` writes a stamp after each successful `fast`/`ci` run:

- `fast` stamp — keyed on the staged tree hash (`git write-tree`), consumed by the pre-commit hook.
- `ci` stamp — keyed on the HEAD commit hash, consumed by the pre-push hook.

If the same tree/commit was already built and tested, the hook skips the redundant run. The stamp invalidates automatically when staged content or HEAD changes. Consequence: commit immediately after implementation is complete; the hook is the gate.

The `integration` stage does not write a stamp — it is a developer convenience and is never a hook gate. To run container tests before push, set `FLOWOS_HOOK_INTEGRATION=1`; the pre-push hook will run `./dev.ps1 integration` instead of `./dev.ps1 ci` when this variable is set.

**`FLOWOS_HOOK_COMPONENT=1`** — a targeted, diff-routed **Component-project** gate on pre-push, much lighter than `FLOWOS_HOOK_CI=1` (the full suite) for UI work (flowos-ops#644). When set, and only when the push's diff vs `origin/main` touches `src/Web/**` or `tests/Component/**`, the hook runs `tests/Component/FlowOS.Tests.Component` and **blocks** on failure — catching the bUnit/Component red class that `./dev.ps1 fast` (pre-commit) routes around and the daemon CI otherwise catches minutes later. It is **opt-in, not default-on**: `dotnet test` on the Component project first builds all of `FlowOS.Web`, ~10s warm but minutes cold, so a default run would make some pushes slow and unpredictable — the exact thing `FLOWOS_HOOK_CI=0` avoids. Unset skips it silently.

## Reading a run's result — a green is not a suite

A gate's exit code answers the question the gate asked, which is rarely the one you are about to report (`AGENTS.md` → *Evidence*). Concretely, on this repo:

- **`fast` exits 0 having only BUILT.** No test runs in it at all. Grep the log for an actual `Passed! - Failed: 0, Passed: N` line before claiming a suite ran — absence of `[FAIL]` is not presence of a pass. `fast` also builds **Debug without `-warnaserror`**, so a `CS8625` that fails CI passes here; run `dotnet build <testproj> -warnaserror` before pushing new code in a test project.
- **The exit code discriminates in ONE direction.** Non-zero proves something went wrong; zero proves nothing. Observed 2026-08-06: `pwsh ./dev.ps1 ci` exited **0** with `dotnet format --verify-no-changes` failing inside it — a step that emits neither `Passed!` nor `Failed!`. After any `ci` run, read the stage lines and the tail, not `$?`:
  `grep -aE "Stage |==>|Failed!|error [A-Z0-9]+" <log> | tail`
- **A filter that matches nothing prints no verdict at all** — not a green `Passed! … Passed: 0`, which is what most people expect. Measured on two hosts and two runners: `--filter FullyQualifiedName~ZzzNoSuchTestExists` emits `A total of 1 test files matched the specified pattern.` and then **nothing**, exit **0**. Read as "the project does not exist" once already; it existed.
- **A PIPE replaces the exit code with the last stage's.** `dotnet build … | tail -25` reports **`tail`'s** status, and `tail` always succeeds — so a failed build is announced as **exit 0**, by the shell and by the agent harness alike. Observed twice in one session on 2026-08-06: two `Build FAILED` runs (a Razor parse error) both surfaced as exit 0, and only reading the log found them; a third, written as `… > log 2>&1; echo "EXIT=$?"`, reported the failure correctly. The inverse also bites and is more confusing because nothing is wrong: a trailing `grep -c error` exits **1** when the count is **0**, so a clean build reports failure. **Redirect to a file and echo `$?` on its own**, or read the log — never let a build's verdict travel through a pipe.
- **126/127 mean the tool never ran** — `dev.ps1` has no exec bit on some hosts, so `./dev.ps1 ci` yields `Permission denied`, exit 126, an empty log, and a companion `grep -c '[FAIL]'` of `0` that is indistinguishable from a clean run. Invoke it as **`pwsh ./dev.ps1 …`**.
- **`--no-build` runs the assembly compiled from the PREVIOUS tree.** After any rebase/merge/checkout that alters source, rebuild — file-scanning guards (touch-target, token-allowlist, page-spec-route) read source off disk and throw `FileNotFound` on files a stale test list still names. A test *count* that differs from a known-good baseline (302 vs 361) is the tell.

## "Is this mine?" — vary exactly one thing, and read the count

Two different disputes hide under one question, and they need **opposite** controls. Pick by what is in doubt.

**"Is it my commit, or was it already broken?" → one host, two commits.** Same machine, same noise, only the code differs:

```bash
git worktree add /tmp/base origin/main && cd /tmp/base && pwsh ./dev.ps1 ci
```

Then the same full run on your branch and compare **counts**, not impressions (`7/3` against `7/3` settled a `main.red` ownership dispute in two minutes). The separate worktree is not optional: the first attempt did a `checkout` in the shared tree, the run returned **empty output, and empty output reads exactly like a result**. Drop it with `git worktree remove /tmp/base`.

**"Is it the code, or is it my machine?" → one commit, two hosts.** Here an identical host is useless — the second host *is* the instrument. A peer's 147 Component failures were pinned this way: the same `3830d3ff`, a second host, `57/57` against their `32/57`, then `1367/1367` against `147` — and the cause was finally named by varying **only the culture** on one host, `LANG=uk_UA.UTF-8` turning 0 failures into exactly their 147 (FlowOS#3717).

Both forms share one precondition: **confirm the same tests ran before comparing verdicts.** The denominator does it — `57` on both hosts, `1367` on both runs. A comparison against a different denominator is two measurements of two things.

## MSBuild node reuse — off locally (#6524)

`MSBUILDDISABLENODEREUSE=1` is set by `dev.ps1` (unless already set) and by `.claude/settings.json` → `env` for Claude sessions, so bare `dotnet build|test|format` in an agent session is covered too. Reason: idle `MSBuild.dll` worker nodes survive a build and accumulate (2.76GB / 11 processes on zenbook, 1.6GB / 7 on a second host, per #6524).

Measured on flowos-dev-host (4 cores), full rebuild, reuse on vs off: `Booking.Application` 7.4s vs 7.5s (3 successive builds); `FlowOS.Web` 226s vs 219s; idle memory after `Web` 2009MB (4 procs) vs 1455MB (1 proc). Reuse bought no measurable latency.

Do **not** also set `UseSharedCompilation=false`: the remaining `VBCSCompiler` is one shared process that exits on its own after ~10 minutes idle, and turning it off doubled compile time (15.8s vs 7.4s). A stuck one is cleared with `dotnet build-server shutdown`. Note `pkill -f MSBuild.dll` matches its own shell — write the pattern as `MSBuil[d].dll`.

## Offloading verbose output

Build and test runs are the noisiest commands in this repo. Two mechanisms keep their bulk out of the main context:

- **Build-output filter hook** — a `PreToolUse(Bash)` hook (`.claude/hooks/filter-build-output.sh`, registered in `.claude/settings.json`) rewrites `dotnet build`, `dotnet test`, and `./dev.ps1 fast|ci|coverage|integration` to drop the per-project `Project -> …/X.dll` success lines while keeping every warning, error, test result, timing, and summary. The original exit code is preserved (via `PIPESTATUS`), so a failing build is never masked. It decides POSITIONALLY, on the parsed leading command — a `git commit -m "… dev.ps1 ci …"` whose message merely mentions a build is left alone (flowos-ops#1594). It ignores commands that already pipe, redirect, chain or span multiple lines, and degrades to a no-op if `python3` or its logic file (`filter-build-output.py`) is unavailable. Set `FLOWOS_BUILD_FILTER=off` to disable for a session.
- **Delegate to a subagent** — for a full test sweep, a long log scan, or fetching/processing large documentation, delegate to a subagent (the Agent tool — e.g. `Explore` for read-only investigation). The verbose output stays in the subagent's context and only a summary returns to the main conversation. Prefer this whenever a command's raw output is large and you only need its conclusion.
