# FlowOS

**English** · [Українська](README.uk.md)

[![.NET](https://img.shields.io/badge/.NET-11-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com)
[![C#](https://img.shields.io/badge/C%23-language-239120?logo=csharp&logoColor=white)](https://learn.microsoft.com/en-us/dotnet/csharp/)
[![Blazor](https://img.shields.io/badge/Blazor-UI-512BD4?logo=blazor&logoColor=white)](https://blazor.net)
[![PostgreSQL](https://img.shields.io/badge/PostgreSQL-DB-4169E1?logo=postgresql&logoColor=white)](https://www.postgresql.org)
[![License](https://img.shields.io/badge/License-Apache%202.0-blue)](LICENSE)
[![OpenSSF Best Practices](https://www.bestpractices.dev/projects/18003/badge)](https://www.bestpractices.dev/projects/18003)

FlowOS is a platform for stable, sustainable human interaction — grounded in trust,
intention, and personal responsibility. It gives practitioners, studios, and students
tools to build real relationships based on earned reputation, not lock-in.

The product is live at **[flowos.in.ua](https://flowos.in.ua)** (production since 2026-08-17), in
Ukrainian. See [Product Constitution](docs/product/product-constitution.md) for the platform's
public commitments and [Mission](docs/product/mission.md) for the philosophical foundation.

## Start Here

Pick the line that describes you; each lands on the right page in one click.

| You are | Start with | Then |
|---|---|---|
| A practitioner, teacher or studio that wants to **use** FlowOS | [flowos.in.ua](https://flowos.in.ua) | [Help centre](https://flowos.in.ua/help) — how-to articles, sources in [`docs/help/articles/`](docs/help/articles/) |
| Someone deciding whether to **trust** it | [Constitution](docs/product/product-constitution.md) | [Mission](docs/product/mission.md) · [Vision](docs/product/vision.md) · [Довіра — trust economy](docs/product/trust-economy.md) |
| A developer who wants to **contribute** | [CONTRIBUTING.md](CONTRIBUTING.md) | [AGENTS.md](AGENTS.md) — the rules for code, tests and PRs · [Code of Conduct](CODE_OF_CONDUCT.md) |
| A developer who wants to **understand the design** | [Architecture overview](docs/architecture/architecture.md) | [Documentation map](docs/README.md) — every area of `docs/` · [Decision Log](docs/domain/decision-log.md) |
| Reporting a **vulnerability** | [SECURITY.md](SECURITY.md) | — never a public issue |

## Repository Status

20 bounded-context modules live under `src/Modules/` (Attendance, Booking, Compliance, ContentHub,
Conversations, CRM, Gamification, Integrations, LearningPaths, Leasing, Memberships, Messenger,
Notifications, Payments, Platform, Practitioner, Relationships, Scheduling, Shop, Telegram); the
`src/Web` host composes them. **Production has served real users at
[flowos.in.ua](https://flowos.in.ua) since 2026-08-17.** Staging is redeployed on every merge to
`main`; production is promoted by hand, by image digest, on any day, from a build that
was verified on staging and has a green `ci` ([release rules](docs/process/project-management/release-windows.md)).

Current milestone and active work are tracked live on the
[GitHub Milestones](https://github.com/DMykhalchenko/FlowOS/milestones) and
[Issues](https://github.com/DMykhalchenko/FlowOS/issues) — there is no static status snapshot here,
because it would go stale. Roadmap *phases* (design intent, not live state):
[Development Roadmap](docs/planning/development-roadmap.md).

## Quality Signals

Every badge below measures **`main`** — not a pull request, not the staging deployment — and is
computed on request from the newest verdict on `main` of **either** of two sources: a run of the
`flowos-ops` daemon's own build-node pipeline, or the `ci` workflow's run on GitHub Actions, whose
`ci-summary` the daemon stores for every run ([flowos-ops#2787](https://github.com/DMykhalchenko/flowos-ops/issues/2787)).
The newer one wins. With no build node online the second source answers alone, so a badge no longer
goes grey just because the daemon's own pipeline is not running.

[![ci](https://img.shields.io/endpoint?url=https%3A%2F%2Fflowos-ops.mykhalchenko.org%2Fbadge%2FDMykhalchenko%2FFlowOS%2Fci.json)](https://github.com/DMykhalchenko/FlowOS/commits/main)
[![coverage](https://img.shields.io/endpoint?url=https%3A%2F%2Fflowos-ops.mykhalchenko.org%2Fbadge%2FDMykhalchenko%2FFlowOS%2Fcoverage.json)](https://flowos-ops.mykhalchenko.org/coverage/DMykhalchenko/FlowOS/latest/)
[![lint-ps1](https://img.shields.io/endpoint?url=https%3A%2F%2Fflowos-ops.mykhalchenko.org%2Fbadge%2FDMykhalchenko%2FFlowOS%2Flint-ps1.json)](docs/process/quality-gates.md)
[![lint-sh](https://img.shields.io/endpoint?url=https%3A%2F%2Fflowos-ops.mykhalchenko.org%2Fbadge%2FDMykhalchenko%2FFlowOS%2Flint-sh.json)](docs/process/quality-gates.md)
[![lint-md](https://img.shields.io/endpoint?url=https%3A%2F%2Fflowos-ops.mykhalchenko.org%2Fbadge%2FDMykhalchenko%2FFlowOS%2Flint-md.json)](docs/process/quality-gates.md)
[![lint-yaml](https://img.shields.io/endpoint?url=https%3A%2F%2Fflowos-ops.mykhalchenko.org%2Fbadge%2FDMykhalchenko%2FFlowOS%2Flint-yaml.json)](docs/process/quality-gates.md)
[![lint-py](https://img.shields.io/endpoint?url=https%3A%2F%2Fflowos-ops.mykhalchenko.org%2Fbadge%2FDMykhalchenko%2FFlowOS%2Flint-py.json)](docs/process/quality-gates.md)
[![secrets](https://img.shields.io/endpoint?url=https%3A%2F%2Fflowos-ops.mykhalchenko.org%2Fbadge%2FDMykhalchenko%2FFlowOS%2Fsecrets.json)](docs/process/quality-gates.md)
[![audit](https://img.shields.io/endpoint?url=https%3A%2F%2Fflowos-ops.mykhalchenko.org%2Fbadge%2FDMykhalchenko%2FFlowOS%2Faudit.json)](docs/process/quality-gates.md)
[![codecov](https://codecov.io/gh/DMykhalchenko/FlowOS/graph/badge.svg)](https://codecov.io/gh/DMykhalchenko/FlowOS)

| Badge | What it measures on `main` |
|---|---|
| **ci** | The verdict of the whole run, from either source — restore, audit, format, lint, `lint-ps1`/`lint-yaml`/`lint-py`/`lint-md`/`lint-sh`, secrets, build, test. The five per-tool linters count toward that verdict since [flowos-ops#1394](https://github.com/DMykhalchenko/flowos-ops/issues/1394); before it they reported beside a green tick without blocking. |
| **coverage** | Line coverage of the full solution. The nightly full run on GitHub Actions (`nightly.yml`, #11149) measures it and carries it in its `ci-summary` (`coverage.line`); the daemon shows the newest of that and its own `coverage` step (flowos-ops#3067). Links to the browsable per-file report for the newest measured commit. Older than 48 h it reads `stale`, and with no reading `not measured` — never a number from nowhere, never 0 %. |
| **codecov** | Line coverage from Codecov (#12611), without EF migrations (`.github/codecov.yml`): those are generated, two thirds of the lines, and nearly all executed, so the **coverage** badge above, which counts them, reads higher. It comes from the `ci` run on `main`, which collects coverage again since that change: every suite `ci` runs, container-backed ones included. The nightly figure above also counts the suites that `ci` skips on a light-scope change. Codecov keeps the per-file history and, for a pull request, the change against its base. |
| **lint-ps1 · lint-sh · lint-md · lint-yaml · lint-py** | One badge per linter, each read from the newest `ci` run on `main`: PSScriptAnalyzer, shellcheck + shfmt, markdownlint, yamllint and ruff. A red says which tool found something. These replaced a single **lint** badge on 2026-12-11: that one meant hadolint on the Dockerfiles, which only a build node runs, so it read `not measured` while the fleet was paused. stylelint + eslint also run in `ci` but have no badge yet. `dotnet format` is the separate `format` step and is covered by **ci**. |
| **secrets** | A `gitleaks` scan of the tree, server-side. The pre-commit hook runs the same config; this is the half that cannot be skipped. Either source: the daemon's `secrets` step, or the `Secret scan (gitleaks, committed tree)` step of the Actions run. |
| **audit** | `dotnet restore` with NuGet auditing — a known-vulnerable dependency fails it. Either source: the daemon's `audit` step, or the `Security scan (vulnerable NuGet packages)` step of the Actions run. |

**A grey badge is not a pass.** Three states are deliberately not green, and none of them shows a
number:

- `not measured` — neither source has a run on `main` that carries that check; a step the Actions
  run recorded as `skipped` counts as not carrying it. Never `0%`: an absent measurement is not a
  measurement of zero.
- `stale <age>` — the newest run that *does* carry it is more than 48 hours old. It reports the age
  rather than the last known value, because a three-day-old `72.4%` is indistinguishable on sight
  from today's.
- a run that reached no verdict — abandoned, superseded, still running — is skipped rather than shown
  as failing. It measured nothing about the commit.

There is no separate badge for `lint-ps1`/`lint-yaml`/`lint-py`/`lint-md`/`lint-sh`: each is a step
of the run, so a red one turns **ci** red and the run names the step.

`main`'s required status check is `ci`, the verdict of the GitHub Actions workflow
[`.github/workflows/ci.yml`](.github/workflows/ci.yml) (read from branch protection 2026-12-10). The
`flowos-ops` daemon also posts a `flowos/ci` status from its own build-node pipeline; which of the two
gates `main` is an owner setting, described in
[GitHub review and protection](docs/process/github-review-and-protection.md). The badges resolve
against the daemon's published results — see
[flowos-ops#1325](https://github.com/DMykhalchenko/flowos-ops/issues/1325) for the endpoint contract
and [Quality Gates](docs/process/quality-gates.md) for what each gate enforces.

## Core References

- [Documentation map](docs/README.md) — the areas of `docs/`, each with its starting page
- [Domain Design Process](docs/architecture/domain-design-process.md) ·
  [Practitioner-First Blueprint](docs/architecture/domain/practitioner-first-blueprint.md)
- [Architecture overview](docs/architecture/architecture.md)
- [Canonical stack](docs/architecture/stack.md)
- [Solution structure](docs/architecture/solution-structure.md)
- [Module boundaries](docs/architecture/module-boundaries.md)
- [Security model](docs/architecture/security.md)
- [Tenant strategy](docs/architecture/tenant-strategy.md)
- [Testing strategy](docs/architecture/testing-strategy.md)

## Open Core

`src/**` (every module, `BuildingBlocks`, the `Web` host) is the kernel: **Apache 2.0, open
forever** — Constitution [Article II.5](docs/product/product-constitution.md) commits to this
irreversibly, and the kernel builds, migrates, and runs standalone with no commercial code
present. `pro/**`, when populated, holds separately-licensed commercial code under its own
`pro/LICENSE` — the boundary runs by directory, never by feature flag, and the kernel never
references it. See [Open-Core Boundary Blueprint](docs/architecture/domain/open-core-boundary-blueprint.md)
for the full structural and licensing model.

## Working Rules

- Read and follow [AGENTS.md](AGENTS.md) before making changes — the canonical operating rules
  (architecture order, module boundaries, testing, GitHub workflow). Claude Code sessions also
  read [CLAUDE.md](CLAUDE.md), which layers on subagents/skills/session-memory guidance.
- The team's own issue, PR and deploy lifecycle runs through the `flowos` CLI (the `flowos-ops`
  daemon tool) — see AGENTS.md → *Tooling, Build & Deploy*. An outside contributor does not need it:
  fork, branch, `git commit -s`, open a PR from the template ([CONTRIBUTING.md](CONTRIBUTING.md)).
- Keep module boundaries explicit and tenant-aware by default.
- Prefer event-driven module interaction over direct coupling.

## Local Quality Gates

Stage-based local entrypoint (`./dev.ps1 <stage>`; PowerShell — install `pwsh` if needed):

- `fast` — restore + build only (**no tests**).
- `build` — explicit build stage.
- `test` — build + the test suites, no coverage.
- `coverage` — tests + Coverlet XML/HTML report.
- `ci` — the local mirror of the `ci` workflow: lint, NuGet audit, strict build, tests with coverage,
  whitespace format check, secret scan, release publish check.
- `integration` — build + every suite including the container-backed ones (`RequiresContainer`),
  with coverage; needs Podman/Docker.
- `e2e` — `RequiresE2E` browser tests against a container stack.
- `setup` — configures `core.hooksPath` to `.githooks`.

`./dev.ps1` accepts more stages (`guards`, `lint`, `format`, `security`, `local`, `demo`, …); the
`ValidateSet` at the top of [`dev.ps1`](dev.ps1) lists every one.

**Gates are non-blocking by default.** Pre-commit runs only fast, non-build checks (secret scan,
staged-file formatting, plus warn-only canon/diagram-drift checks); pre-push skips local CI
entirely. The real build+test gate runs on push, in `ci`. Deployment is daemon/CLI-driven: the `image`
workflow only builds and pushes the container image, and the daemon decides what reaches a stand (see
`docs/adr/0008-cloud-hosting-and-cloudflare-edge.md`).
Opt in to synchronous local gates with `FLOWOS_HOOK_BUILD=1` (pre-commit runs `fast`) or
`FLOWOS_HOOK_CI=1` (pre-push runs `ci`).

## License

Licensed under the Apache License, Version 2.0. See [LICENSE](LICENSE).

The names «FlowOS» and «Довіра» and the FlowOS logo are not licensed under Apache-2.0: a fork uses its own
name. What is allowed without asking is in [TRADEMARKS.md](TRADEMARKS.md).
